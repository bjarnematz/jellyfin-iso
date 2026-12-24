using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// Reads the playlists of decrypted Blu-ray folders.
/// </summary>
internal static class BlurayReader
{
    private const int TicksPerSecond = 45000;

    private const byte EndlessStill = 2;

    // A transport stream packet with its arrival time
    private const int SourcePacketSize = 192;
    private const int SourcePacketCountOffset = 56;

    private static readonly TimeSpan _sameLengthTolerance = TimeSpan.FromSeconds(5);

    // Clips usually start and end a few frames apart from what the playlist says
    private static readonly TimeSpan _cutTolerance = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Reads all playlists of a Blu-ray.
    /// </summary>
    /// <param name="path">The path to the BDMV folder or to its parent folder.</param>
    /// <returns>The playlists, empty if the path isn't a readable Blu-ray.</returns>
    public static IReadOnlyList<DiscTitle> ReadTitles(string path)
    {
        var root = GetRoot(path);
        if (root is null)
        {
            return [];
        }

        var playlists = GetFolder(root, "PLAYLIST");
        var streams = GetFiles(GetFolder(root, "STREAM"), ".m2ts");
        var clips = GetFiles(GetFolder(root, "CLIPINF"), ".clpi");

        var titles = new List<DiscTitle>();
        foreach (var (name, file) in GetFiles(playlists, ".mpls"))
        {
            if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                continue;
            }

            try
            {
                var title = ReadPlaylist(File.ReadAllBytes(file.FullName), number, streams, clips);
                if (title is not null)
                {
                    titles.Add(title);
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                // Damaged playlist
            }
        }

        return titles.OrderBy(t => t.Number).ToList();
    }

    /// <summary>
    /// Selects the main feature.
    /// </summary>
    /// <param name="titles">The playlists of the disc.</param>
    /// <returns>The main playlist, or <c>null</c> if there are no usable playlists.</returns>
    public static DiscTitle? SelectMainTitle(IReadOnlyList<DiscTitle> titles)
    {
        // Menus and decoys repeat the same few clips, often for many hours
        var candidates = titles.Where(t => !IsLoop(t)).ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        // Discs hold several playlists of the same length, for example one for each menu language.
        // The feature has the best picture, and its regular playlist offers the most streams and chapters.
        var longest = candidates.Max(t => t.Duration);
        return candidates
            .Where(t => longest - t.Duration <= _sameLengthTolerance)
            .OrderByDescending(t => t.Size)
            .ThenByDescending(t => t.Streams.Count)
            .ThenByDescending(t => t.Chapters.Count)
            .ThenBy(t => t.Number)
            .First();
    }

    /// <summary>
    /// Reads the title from the library information, which not every disc has.
    /// </summary>
    /// <param name="path">The path to the BDMV folder or to its parent folder.</param>
    /// <returns>The title, or <c>null</c> if there is none.</returns>
    public static string? ReadName(string path)
    {
        var folder = GetRoot(path);
        foreach (var name in (string[])["META", "DL"])
        {
            folder = folder is null ? null : GetFolder(folder, name);
        }

        var file = GetFiles(folder, ".xml")
            .Where(f => f.Key.StartsWith("bdmt_", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.Key.EndsWith("deu", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(f => f.Key.EndsWith("eng", StringComparison.OrdinalIgnoreCase))
            .Select(f => f.Value)
            .FirstOrDefault();
        if (file is null)
        {
            return null;
        }

        try
        {
            using var reader = XmlReader.Create(file.FullName, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            var title = XDocument.Load(reader).Descendants().FirstOrDefault(e => e.Name.LocalName == "name")?.Value;

            // Many discs only name the format
            title = title?.Replace("Blu-ray", string.Empty, StringComparison.OrdinalIgnoreCase).Trim(' ', '-', '\u2122', '\u00AE', '(', ')');
            return string.IsNullOrEmpty(title) ? null : title;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>
    /// Compares the stream files with the sizes which their clip information names.
    /// </summary>
    /// <param name="path">The path to the BDMV folder or to its parent folder.</param>
    /// <returns>The number of missing bytes.</returns>
    public static long GetMissingBytes(string path)
    {
        var root = GetRoot(path);
        if (root is null)
        {
            return 0;
        }

        var streams = GetFiles(GetFolder(root, "STREAM"), ".m2ts");
        var missing = 0L;
        foreach (var (name, file) in GetFiles(GetFolder(root, "CLIPINF"), ".clpi"))
        {
            var data = File.ReadAllBytes(file.FullName);
            if (data.Length >= SourcePacketCountOffset + 4 && data.AsSpan().StartsWith("HDMV"u8))
            {
                var expected = GetUInt32(data, SourcePacketCountOffset) * (long)SourcePacketSize;
                missing += Math.Max(0, expected - (streams.TryGetValue(name, out var stream) ? stream.Length : 0));
            }
        }

        return missing;
    }

    /// <summary>
    /// Gets a value indicating whether a playlist repeats its clips, like menus and decoys do.
    /// </summary>
    /// <param name="title">The playlist.</param>
    /// <returns><c>true</c> if the playlist is a loop.</returns>
    internal static bool IsLoop(DiscTitle title)
        => title.Segments.Count > 1
            && title.Segments.Select(s => (s.Files[0], s.Start, s.InPoint)).Distinct().Count() * 2 <= title.Segments.Count;

    private static DiscTitle? ReadPlaylist(
        byte[] data,
        int number,
        Dictionary<string, FileInfo> streamFiles,
        Dictionary<string, FileInfo> clipFiles)
    {
        if (!data.AsSpan().StartsWith("MPLS"u8))
        {
            return null;
        }

        var playlist = (int)GetUInt32(data, 8);
        var itemCount = GetUInt16(data, playlist + 6);
        var position = playlist + 10;

        var segments = new List<DiscSegment>(itemCount);
        var starts = new List<(TimeSpan Elapsed, uint InTime)>(itemCount);
        IReadOnlyList<DiscStream> streams = [];
        var elapsed = TimeSpan.Zero;
        var hasEndlessStill = false;
        var clipTimes = new Dictionary<string, (uint Start, uint End)?>(StringComparer.Ordinal);

        for (var i = 0; i < itemCount; i++)
        {
            var clip = Encoding.ASCII.GetString(data.AsSpan(position + 2, 5));
            var isMultiAngle = (GetUInt16(data, position + 11) & 0x10) != 0;
            var inTime = GetUInt32(data, position + 14);
            var outTime = GetUInt32(data, position + 18);
            if (!streamFiles.TryGetValue(clip, out var file) || outTime < inTime)
            {
                return null;
            }

            if (!clipTimes.TryGetValue(clip, out var clipTime))
            {
                clipTime = clipFiles.TryGetValue(clip, out var clipFile) ? ReadClipTimes(File.ReadAllBytes(clipFile.FullName)) : null;
                clipTimes[clip] = clipTime;
            }

            var duration = ToTimeSpan(outTime - inTime);
            segments.Add(new DiscSegment([file.FullName], 0, file.Length, duration)
            {
                IsWholeFile = true,
                InPoint = clipTime is not null && ToTimeSpan(inTime) - ToTimeSpan(clipTime.Value.Start) > _cutTolerance ? ToTimeSpan(inTime) : null,
                OutPoint = clipTime is not null && ToTimeSpan(clipTime.Value.End) - ToTimeSpan(outTime) > _cutTolerance ? ToTimeSpan(outTime) : null
            });

            hasEndlessStill |= GetByte(data, position + 31) == EndlessStill;
            starts.Add((elapsed, inTime));
            elapsed += duration;

            if (i == 0)
            {
                var table = position + 34;
                if (isMultiAngle)
                {
                    table += 2 + ((GetByte(data, table) - 1) * 10);
                }

                streams = ReadStreams(data, table);
            }

            position += 2 + GetUInt16(data, position);
        }

        if (segments.Count == 0)
        {
            return null;
        }

        return new DiscTitle(number, segments, streams, ReadChapters(data, starts, elapsed))
        {
            HasEndlessStill = hasEndlessStill
        };
    }

    private static List<TimeSpan> ReadChapters(byte[] data, List<(TimeSpan Elapsed, uint InTime)> starts, TimeSpan duration)
    {
        var chapters = new List<TimeSpan>();
        var marks = (int)GetUInt32(data, 12);
        if (marks == 0)
        {
            return chapters;
        }

        var count = GetUInt16(data, marks + 4);
        for (var i = 0; i < count; i++)
        {
            var mark = marks + 6 + (i * 14);
            var item = GetUInt16(data, mark + 2);
            var time = GetUInt32(data, mark + 4);
            if (GetByte(data, mark + 1) != 1 || item >= starts.Count || time < starts[item].InTime)
            {
                continue;
            }

            var chapter = starts[item].Elapsed + ToTimeSpan(time - starts[item].InTime);
            if (chapter < duration)
            {
                chapters.Add(chapter);
            }
        }

        return chapters.Distinct().Order().ToList();
    }

    private static List<DiscStream> ReadStreams(byte[] data, int table)
    {
        var streams = new List<DiscStream>();
        var videoCount = GetByte(data, table + 4);
        var audioCount = GetByte(data, table + 5);
        var count = videoCount + audioCount + GetByte(data, table + 6);
        var position = table + 16;
        for (var i = 0; i < count; i++)
        {
            var type = GetByte(data, position + 1);
            var id = type switch
            {
                1 => GetUInt16(data, position + 2),
                _ => 0
            };

            position += 1 + GetByte(data, position);

            var codingType = GetByte(data, position + 1);
            var languageOffset = codingType switch
            {
                0x01 or 0x02 or 0x1B or 0x20 or 0x24 or 0xEA => -1,
                0x90 or 0x91 => 2,
                _ => 3
            };

            // Streams of other types come from additional clips, which aren't part of the played file
            if (id != 0)
            {
                streams.Add(new DiscStream(id, null, languageOffset < 0 ? null : ReadLanguage(data, position + languageOffset))
                {
                    IsAudio = i >= videoCount && i < videoCount + audioCount
                });
            }

            position += 1 + GetByte(data, position);
        }

        return streams;
    }

    private static string? ReadLanguage(byte[] data, int offset)
    {
        var code = Encoding.ASCII.GetString(data.AsSpan(offset, 3)).ToLowerInvariant();
        return code.All(char.IsAsciiLetterLower) ? code : null;
    }

    private static (uint Start, uint End)? ReadClipTimes(byte[] data)
    {
        if (!data.AsSpan().StartsWith("HDMV"u8))
        {
            return null;
        }

        try
        {
            // Clips with several timelines can't be cut by time
            var sequences = (int)GetUInt32(data, 8);
            if (GetByte(data, sequences + 5) != 1 || GetByte(data, sequences + 10) != 1)
            {
                return null;
            }

            return (GetUInt32(data, sequences + 18), GetUInt32(data, sequences + 22));
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static DirectoryInfo? GetRoot(string path)
    {
        var root = new DirectoryInfo(path);
        return root.Exists ? GetFolder(root, "BDMV") ?? root : null;
    }

    private static DirectoryInfo? GetFolder(DirectoryInfo parent, string name)
        => parent.EnumerateDirectories().FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, FileInfo> GetFiles(DirectoryInfo? folder, string extension)
    {
        var files = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        if (folder is not null)
        {
            foreach (var file in folder.EnumerateFiles().Where(f => f.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase)))
            {
                files.TryAdd(Path.GetFileNameWithoutExtension(file.Name), file);
            }
        }

        return files;
    }

    private static TimeSpan ToTimeSpan(uint time)
        => TimeSpan.FromTicks(time * TimeSpan.TicksPerSecond / TicksPerSecond);

    private static byte GetByte(byte[] data, int offset)
        => data.AsSpan(offset, 1)[0];

    private static ushort GetUInt16(byte[] data, int offset)
        => BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset, 2));

    private static uint GetUInt32(byte[] data, int offset)
        => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4));
}
