using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// Reads the title structure of decrypted DVD images and VIDEO_TS folders.
/// </summary>
internal static class DvdReader
{
    /// <summary>
    /// The id of the video stream, which is the same on all DVDs.
    /// </summary>
    public const int VideoStreamId = 0x1E0;

    private const int SectorSize = 2048;

    // VIDEO_TS.IFO is the first video file on a disc, right behind the file system.
    private const int MaxMenuSearchSectors = 32 * 1024;
    private const int MaxIfoSectors = 8 * 1024;

    // Discs pad titles with cells that last for many seconds but hold next to no data.
    private const int MinCellBytesPerSecond = 12_500;

    private static readonly TimeSpan _sameLengthTolerance = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Reads all titles of a DVD.
    /// </summary>
    /// <param name="path">The path to an image, to a VIDEO_TS folder or to its parent folder.</param>
    /// <returns>The titles, empty if the path isn't a readable DVD.</returns>
    public static IReadOnlyList<DiscTitle> ReadTitles(string path)
    {
        IDvdSource? source = File.Exists(path) ? ImageSource.Open(path) : FolderSource.Open(path);
        if (source is null)
        {
            return [];
        }

        using (source)
        {
            var menu = source.ReadMenuInfo();
            var titleSets = new Dictionary<int, byte[]?>();
            var titles = new List<DiscTitle>();

            var tableStart = GetSectorOffset(menu, 0xC4);
            var count = GetUInt16(menu, tableStart);
            for (var i = 0; i < count; i++)
            {
                var entry = tableStart + 8 + (i * 12);
                if (entry + 12 > menu.Length)
                {
                    break;
                }

                var titleSet = menu[entry + 6];
                if (!titleSets.TryGetValue(titleSet, out var info))
                {
                    info = source.ReadTitleSetInfo(titleSet, GetUInt32(menu, entry + 8));
                    titleSets[titleSet] = info;
                }

                if (info is null)
                {
                    continue;
                }

                DiscTitle? title;
                try
                {
                    title = ReadTitle(source, info, i + 1, titleSet, menu[entry + 7]);
                }
                catch (ArgumentOutOfRangeException)
                {
                    // Copy protections add titles which point to nowhere
                    continue;
                }

                if (title is not null)
                {
                    titles.Add(title);
                }
            }

            return titles;
        }
    }

    /// <summary>
    /// Selects the main feature.
    /// </summary>
    /// <param name="titles">The titles of the disc.</param>
    /// <returns>The main title, or <c>null</c> if there are no titles.</returns>
    public static DiscTitle? SelectMainTitle(IReadOnlyList<DiscTitle> titles)
    {
        if (titles.Count == 0)
        {
            return null;
        }

        var longest = titles.Max(t => t.Duration);
        return titles
            .Where(t => longest - t.Duration <= _sameLengthTolerance)
            .OrderByDescending(t => t.Size)
            .ThenByDescending(t => t.Chapters.Count)
            .ThenBy(t => t.Number)
            .First();
    }

    /// <summary>
    /// Reads the volume name of an image.
    /// </summary>
    /// <param name="path">The path to the DVD.</param>
    /// <returns>The name, or <c>null</c> for folders and unnamed discs.</returns>
    public static string? ReadName(string path)
    {
        var name = ReadVolumeDescriptor(path) is { } volume ? Encoding.ASCII.GetString(volume, 40, 32).Trim(' ', '\0') : null;
        return string.IsNullOrEmpty(name) ? null : name;
    }

    /// <summary>
    /// Compares the size of the DVD with the size which its file system or its title sets name.
    /// </summary>
    /// <param name="path">The path to an image, to a VIDEO_TS folder or to its parent folder.</param>
    /// <returns>The number of missing bytes.</returns>
    public static long GetMissingBytes(string path)
    {
        if (!File.Exists(path))
        {
            return FolderSource.Open(path)?.GetMissingBytes() ?? 0;
        }

        return ReadVolumeDescriptor(path) is { } volume
            ? Math.Max(0, (BinaryPrimitives.ReadUInt32LittleEndian(volume.AsSpan(80)) * (long)SectorSize) - new FileInfo(path).Length)
            : 0;
    }

    private static byte[]? ReadVolumeDescriptor(string path)
    {
        const int VolumeDescriptorSector = 16;

        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        stream.Position = VolumeDescriptorSector * SectorSize;
        var data = new byte[SectorSize];
        return stream.ReadAtLeast(data, SectorSize, false) == SectorSize && data.AsSpan().StartsWith("\u0001CD001"u8) ? data : null;
    }

    private static DiscTitle? ReadTitle(IDvdSource source, byte[] info, int number, int titleSet, int titleInSet)
    {
        var chapterTable = GetSectorOffset(info, 0xC8);
        var titleCount = GetUInt16(info, chapterTable);
        if (titleInSet < 1 || titleInSet > titleCount)
        {
            return null;
        }

        var tableEnd = (int)GetUInt32(info, chapterTable + 4) + 1;
        var chapterStart = (int)GetUInt32(info, chapterTable + 8 + ((titleInSet - 1) * 4));
        var chapterEnd = titleInSet < titleCount
            ? (int)GetUInt32(info, chapterTable + 8 + (titleInSet * 4))
            : tableEnd;

        var chapterEntries = new List<(int Chain, int Program)>();
        for (var position = chapterStart; position + 4 <= chapterEnd; position += 4)
        {
            chapterEntries.Add((GetUInt16(info, chapterTable + position), GetUInt16(info, chapterTable + position + 2)));
        }

        var chainTable = GetSectorOffset(info, 0xCC);
        var chainCount = GetUInt16(info, chainTable);
        var cells = new List<Cell>();
        var chapters = new List<TimeSpan>();
        var firstChain = -1;
        var elapsed = TimeSpan.Zero;

        foreach (var chainNumber in chapterEntries.Select(e => e.Chain).Distinct())
        {
            if (chainNumber < 1 || chainNumber > chainCount)
            {
                continue;
            }

            var chain = chainTable + (int)GetUInt32(info, chainTable + 8 + ((chainNumber - 1) * 8) + 4);
            var programs = chapterEntries.Where(e => e.Chain == chainNumber).Select(e => e.Program).ToHashSet();
            if (firstChain < 0)
            {
                firstChain = chain;
            }

            var programCount = GetByte(info, chain + 2);
            var cellCount = GetByte(info, chain + 3);
            var programMap = chain + GetUInt16(info, chain + 0xE6);
            var playbackTable = chain + GetUInt16(info, chain + 0xE8);
            var positionTable = chain + GetUInt16(info, chain + 0xEA);
            var chapterCells = programs
                .Where(p => p >= 1 && p <= programCount)
                .Select(p => (int)GetByte(info, programMap + p - 1))
                .ToHashSet();

            for (var i = 0; i < cellCount; i++)
            {
                var entry = playbackTable + (i * 24);
                var flags = GetByte(info, entry);

                // Only the first cell of an angle block belongs to the default angle
                var blockMode = flags >> 6;
                var isOtherAngle = blockMode > 1;
                var duration = ReadTime(info, entry + 4);
                var first = GetUInt32(info, entry + 8);
                var last = GetUInt32(info, entry + 20);
                var isPadding = last < first
                    || duration <= TimeSpan.Zero
                    || (last - first + 1L) * SectorSize < duration.TotalSeconds * MinCellBytesPerSecond;

                if (chapterCells.Contains(i + 1) && (chapters.Count == 0 || chapters[^1] != elapsed))
                {
                    chapters.Add(elapsed);
                }

                if (isOtherAngle || isPadding)
                {
                    continue;
                }

                cells.Add(new Cell(first, last, GetUInt16(info, positionTable + (i * 4)), duration));
                elapsed += duration;
            }
        }

        if (cells.Count == 0)
        {
            return null;
        }

        // Padding at the end of a title may have had its own chapter
        chapters.RemoveAll(c => c >= elapsed);

        var segments = new List<DiscSegment>();
        for (var i = 0; i < cells.Count;)
        {
            var first = cells[i];
            var last = first;
            var duration = first.Duration;
            for (i++; i < cells.Count && cells[i].First == last.Last + 1 && cells[i].VobId == last.VobId; i++)
            {
                last = cells[i];
                duration += last.Duration;
            }

            var segment = source.GetSegment(titleSet, info, first.First, last.Last, duration);
            if (segment is null)
            {
                return null;
            }

            segments.Add(segment);
        }

        return new DiscTitle(number, segments, ReadStreams(info, firstChain), chapters);
    }

    private static List<DiscStream> ReadStreams(byte[] info, int chain)
    {
        var video = GetByte(info, 0x200);
        var isPal = ((video >> 4) & 3) == 1;
        var isWide = ((video >> 2) & 3) == 3;
        var streams = new List<DiscStream>
        {
            new(VideoStreamId, (video >> 6) == 0 ? "mpeg1video" : "mpeg2video", null)
        };

        var audioCount = Math.Min(GetUInt16(info, 0x202), (ushort)8);
        for (var i = 0; i < audioCount; i++)
        {
            var control = GetByte(info, chain + 0x0C + (i * 2));
            if ((control & 0x80) == 0)
            {
                continue;
            }

            var attributes = 0x204 + (i * 8);
            var number = control & 7;
            var (id, codec) = (GetByte(info, attributes) >> 5) switch
            {
                0 => (0x80 + number, "ac3"),
                2 or 3 => (0x1C0 + number, "mp2"),
                4 => (0xA0 + number, "pcm_dvd"),
                6 => (0x88 + number, "dts"),
                _ => (0, null)
            };

            if (codec is null || streams.Exists(s => s.Id == id))
            {
                continue;
            }

            streams.Add(new DiscStream(id, codec, ReadLanguage(info, attributes + 2))
            {
                IsAudio = true,
                Title = GetByte(info, attributes + 5) switch
                {
                    2 => "Audio description",
                    3 or 4 => "Commentary",
                    _ => null
                }
            });
        }

        var palette = ReadPalette(info, chain + 0xA4, isPal);
        var subtitleCount = Math.Min(GetUInt16(info, 0x254), (ushort)32);
        for (var i = 0; i < subtitleCount; i++)
        {
            var control = chain + 0x1C + (i * 4);
            if ((GetByte(info, control) & 0x80) == 0)
            {
                continue;
            }

            var id = 0x20 + (GetByte(info, isWide ? control + 1 : control) & 0x1F);
            if (streams.Exists(s => s.Id == id))
            {
                continue;
            }

            var attributes = 0x256 + (i * 6);
            var kind = GetByte(info, attributes + 5);
            streams.Add(new DiscStream(id, "dvd_subtitle", ReadLanguage(info, attributes + 2))
            {
                Title = kind switch
                {
                    5 or 6 or 7 => "SDH",
                    13 or 14 or 15 => "Commentary",
                    _ => null
                },
                IsForced = kind == 9,
                ExtraData = palette
            });
        }

        return streams;
    }

    private static string? ReadLanguage(byte[] info, int offset)
    {
        var code = Encoding.ASCII.GetString(info.AsSpan(offset, 2)).ToLowerInvariant();
        code = code switch
        {
            "iw" => "he",
            "in" => "id",
            "ji" => "yi",
            _ => code
        };

        if (!char.IsAsciiLetterLower(code[0]) || !char.IsAsciiLetterLower(code[1]))
        {
            return null;
        }

        try
        {
            var language = CultureInfo.GetCultureInfo(code).ThreeLetterISOLanguageName;
            return language.Length == 3 ? language : null;
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }

    // The decoder expects the palette in the format of the header of an .idx file.
    private static byte[] ReadPalette(byte[] info, int offset, bool isPal)
    {
        var colors = new string[16];
        for (var i = 0; i < colors.Length; i++)
        {
            var y = 1.164 * (GetByte(info, offset + (i * 4) + 1) - 16);
            var cr = GetByte(info, offset + (i * 4) + 2) - 128;
            var cb = GetByte(info, offset + (i * 4) + 3) - 128;
            var r = ToColor(y + (1.596 * cr));
            var g = ToColor(y - (0.813 * cr) - (0.391 * cb));
            var b = ToColor(y + (2.018 * cb));
            colors[i] = string.Create(CultureInfo.InvariantCulture, $"{r:x2}{g:x2}{b:x2}");
        }

        return Encoding.ASCII.GetBytes($"size: 720x{(isPal ? "576" : "480")}\npalette: {string.Join(", ", colors)}\n");

        static byte ToColor(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
    }

    private static TimeSpan ReadTime(byte[] data, int offset)
    {
        var frames = GetByte(data, offset + 3);
        var framesPerSecond = (frames >> 6) == 1 ? 25.0 : 30000 / 1001.0;
        return new TimeSpan(FromBcd(GetByte(data, offset)), FromBcd(GetByte(data, offset + 1)), FromBcd(GetByte(data, offset + 2)))
            + TimeSpan.FromSeconds(FromBcd((byte)(frames & 0x3F)) / framesPerSecond);

        static int FromBcd(byte value) => ((value >> 4) * 10) + (value & 0xF);
    }

    private static int GetSectorOffset(byte[] data, int offset)
        => checked((int)Math.Min(GetUInt32(data, offset) * (long)SectorSize, int.MaxValue));

    private static byte GetByte(byte[] data, int offset)
        => data.AsSpan(offset, 1)[0];

    private static ushort GetUInt16(byte[] data, int offset)
        => BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset, 2));

    private static uint GetUInt32(byte[] data, int offset)
        => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4));

    private interface IDvdSource : IDisposable
    {
        byte[] ReadMenuInfo();

        byte[]? ReadTitleSetInfo(int titleSet, uint sector);

        DiscSegment? GetSegment(int titleSet, byte[] info, uint firstSector, uint lastSector, TimeSpan duration);
    }

    private readonly record struct Cell(uint First, uint Last, int VobId, TimeSpan Duration);

    private sealed class ImageSource : IDvdSource
    {
        private readonly string _path;
        private readonly FileStream _stream;
        private readonly long _menuSector;
        private readonly Dictionary<int, long> _titleSetSectors = [];

        private ImageSource(string path, FileStream stream, long menuSector)
        {
            _path = path;
            _stream = stream;
            _menuSector = menuSector;
        }

        public static ImageSource? Open(string path)
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 256 * 1024);
            try
            {
                var buffer = new byte[SectorSize];
                for (var sector = 0; sector < MaxMenuSearchSectors; sector++)
                {
                    if (stream.ReadAtLeast(buffer, SectorSize, false) < SectorSize)
                    {
                        break;
                    }

                    if (buffer.AsSpan().StartsWith("DVDVIDEO-VMG"u8))
                    {
                        var source = new ImageSource(path, stream, sector);
                        stream = null;
                        return source;
                    }
                }

                return null;
            }
            finally
            {
                stream?.Dispose();
            }
        }

        public byte[] ReadMenuInfo()
            => ReadInfo(_menuSector, "DVDVIDEO-VMG"u8) ?? throw new InvalidDataException("The DVD has no title table.");

        public byte[]? ReadTitleSetInfo(int titleSet, uint sector)
        {
            // Title sets are addressed relative to VIDEO_TS.IFO
            var info = ReadInfo(_menuSector + sector, "DVDVIDEO-VTS"u8);
            if (info is not null)
            {
                _titleSetSectors[titleSet] = _menuSector + sector;
            }

            return info;
        }

        public DiscSegment? GetSegment(int titleSet, byte[] info, uint firstSector, uint lastSector, TimeSpan duration)
        {
            var vobSector = _titleSetSectors[titleSet] + GetUInt32(info, 0xC4);
            var start = (vobSector + firstSector) * SectorSize;
            var size = (lastSector - firstSector + 1L) * SectorSize;
            return start + size <= _stream.Length ? new DiscSegment([_path], start, size, duration) : null;
        }

        public void Dispose() => _stream.Dispose();

        private byte[]? ReadInfo(long sector, ReadOnlySpan<byte> magic)
        {
            if ((sector + 1) * SectorSize > _stream.Length)
            {
                return null;
            }

            _stream.Position = sector * SectorSize;
            var header = new byte[SectorSize];
            _stream.ReadExactly(header);
            if (!header.AsSpan().StartsWith(magic))
            {
                return null;
            }

            // The last sector of the information table
            var sectors = Math.Min(GetUInt32(header, 0x1C) + 1L, MaxIfoSectors);
            var data = new byte[Math.Min(sectors * SectorSize, _stream.Length - (sector * SectorSize))];
            _stream.Position = sector * SectorSize;
            _stream.ReadExactly(data);
            return data;
        }
    }

    private sealed class FolderSource : IDvdSource
    {
        private readonly Dictionary<string, FileInfo> _files;

        private FolderSource(Dictionary<string, FileInfo> files)
        {
            _files = files;
        }

        public static FolderSource? Open(string path)
        {
            var folder = new DirectoryInfo(path);
            if (!folder.Exists)
            {
                return null;
            }

            folder = folder.EnumerateDirectories().FirstOrDefault(d => d.Name.Equals("VIDEO_TS", StringComparison.OrdinalIgnoreCase)) ?? folder;
            var files = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in folder.EnumerateFiles())
            {
                files.TryAdd(file.Name, file);
            }

            return files.ContainsKey("VIDEO_TS.IFO") ? new FolderSource(files) : null;
        }

        public long GetMissingBytes()
        {
            var missing = 0L;
            foreach (var (name, info) in _files)
            {
                if (!name.StartsWith("VTS_", StringComparison.OrdinalIgnoreCase) || !name.EndsWith("_0.IFO", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // The last sector of the title set, which ends with a copy of the information file
                var data = File.ReadAllBytes(info.FullName);
                var expected = data.Length < 16 ? 0 : (GetUInt32(data, 12) + 1L) * SectorSize;
                var size = _files.Where(f => f.Key.StartsWith(name[..^5], StringComparison.OrdinalIgnoreCase)).Sum(f => f.Value.Length);
                missing += Math.Max(0, expected - size);
            }

            return missing;
        }

        public byte[] ReadMenuInfo() => File.ReadAllBytes(_files["VIDEO_TS.IFO"].FullName);

        public byte[]? ReadTitleSetInfo(int titleSet, uint sector)
            => _files.TryGetValue(string.Create(CultureInfo.InvariantCulture, $"VTS_{titleSet:D2}_0.IFO"), out var file)
                ? File.ReadAllBytes(file.FullName)
                : null;

        public DiscSegment? GetSegment(int titleSet, byte[] info, uint firstSector, uint lastSector, TimeSpan duration)
        {
            var files = new List<string>();
            var total = 0L;
            for (var i = 1; i < 10 && _files.TryGetValue(string.Create(CultureInfo.InvariantCulture, $"VTS_{titleSet:D2}_{i}.VOB"), out var file); i++)
            {
                files.Add(file.FullName);
                total += file.Length;
            }

            var start = firstSector * (long)SectorSize;
            var size = (lastSector - firstSector + 1L) * SectorSize;
            return start + size <= total ? new DiscSegment(files, start, size, duration) : null;
        }

        public void Dispose()
        {
        }
    }
}
