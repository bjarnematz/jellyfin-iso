using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Jellyfin.Extensions;
using MediaBrowser.Common.Extensions;
using MediaBrowser.MediaEncoding.Probing;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// Makes a title of a disc available to FFmpeg.
/// </summary>
internal static class DiscScript
{
    /// <summary>
    /// Writes a script for the concat demuxer which plays a title.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="discPath">The path of the disc.</param>
    /// <param name="folder">The folder for the script.</param>
    /// <returns>The path of the script.</returns>
    public static string Write(DiscTitle title, string discPath, string folder)
    {
        Directory.CreateDirectory(folder);
        var scriptPath = Path.Join(folder, discPath.GetMD5().ToString("N", CultureInfo.InvariantCulture) + ".ffconcat");

        var script = new StringBuilder("ffconcat version 1.0\n");

        // Without these the streams would be numbered in the order in which they appear,
        // which may be minutes into the title for subtitles.
        foreach (var stream in title.Streams.Where(s => s.Codec is not null))
        {
            script.Append("stream\n")
                .Append(CultureInfo.InvariantCulture, $"exact_stream_id 0x{stream.Id:x}\n")
                .Append(CultureInfo.InvariantCulture, $"stream_codec {stream.Codec}\n");
            if (stream.ExtraData is not null)
            {
                script.Append(CultureInfo.InvariantCulture, $"stream_extradata {Convert.ToHexStringLower(stream.ExtraData)}\n");
            }
        }

        foreach (var segment in title.Segments)
        {
            script.Append("file '").Append(Escape(GetInput(segment, scriptPath))).Append("'\n")
                .Append(CultureInfo.InvariantCulture, $"duration {segment.Duration.TotalSeconds:F6}\n");
            if (segment.InPoint is not null)
            {
                script.Append(CultureInfo.InvariantCulture, $"inpoint {segment.InPoint.Value.TotalSeconds:F6}\n");
            }

            if (segment.OutPoint is not null)
            {
                script.Append(CultureInfo.InvariantCulture, $"outpoint {segment.OutPoint.Value.TotalSeconds:F6}\n");
            }
        }

        WriteIfChanged(scriptPath, script.ToString());
        return scriptPath;
    }

    /// <summary>
    /// Completes the result of FFprobe with the information of the disc.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="result">The result of probing the script or, for titles with detected streams, the first file.</param>
    public static void Apply(DiscTitle title, InternalMediaInfoResult result)
    {
        var streams = result.Streams?.ToList() ?? [];

        // Broken streams at the end can be hidden without changing the numbers of the others
        while (streams.Count > 0 && streams[^1].CodecType == CodecType.Audio && streams[^1].Channels is null or 0)
        {
            streams.RemoveAt(streams.Count - 1);
        }

        var declared = title.Streams.Where(s => s.Codec is not null).ToList();
        for (var i = 0; i < streams.Count; i++)
        {
            var stream = streams[i];
            var info = declared.Count > 0
                ? declared.ElementAtOrDefault(i)
                : title.Streams.FirstOrDefault(s => s.Id == ParseId(stream.Id));
            if (info is null)
            {
                continue;
            }

            var tags = stream.Tags is null
                ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string?>(stream.Tags, StringComparer.OrdinalIgnoreCase);
            if (info.Language is not null)
            {
                tags["language"] = info.Language;
            }

            if (info.Title is not null)
            {
                tags["title"] = info.Title;
            }

            stream.Tags = tags;

            if (info.IsForced)
            {
                stream.Disposition = new Dictionary<string, int>(stream.Disposition ?? new Dictionary<string, int>())
                {
                    ["forced"] = 1
                };
            }
        }

        result.Streams = streams;

        var seconds = title.Duration.TotalSeconds;
        result.Format ??= new MediaFormatInfo();
        result.Format.FormatName = declared.Count > 0 ? "mpeg" : "mpegts";
        result.Format.Duration = seconds.ToString("F6", CultureInfo.InvariantCulture);
        result.Format.Size = title.Size.ToString(CultureInfo.InvariantCulture);
        result.Format.BitRate = ((long)(title.Size * 8 / seconds)).ToString(CultureInfo.InvariantCulture);
        result.Chapters = title.Chapters
            .Select((start, index) => new MediaChapter
            {
                Id = index,
                StartTime = start.TotalSeconds.ToString("F6", CultureInfo.InvariantCulture)
            })
            .ToList();
    }

    private static int? ParseId(string? id)
        => id is not null
            && id.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(id.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
                ? value
                : null;

    private static string GetInput(DiscSegment segment, string scriptPath)
    {
        var input = "file:" + segment.Files[0];
        if (segment.IsWholeFile)
        {
            return input;
        }

        if (segment.Files.Count > 1)
        {
            // All segments of a folder read the same files, so the list only depends on the first one
            var listPath = string.Concat(Path.ChangeExtension(scriptPath, null), "-", segment.Files[0].GetMD5().ToString("N", CultureInfo.InvariantCulture), ".list");
            WriteIfChanged(listPath, string.Concat(segment.Files.Select(f => "file:" + f + "\n")));
            input = "concatf:" + listPath;
        }

        return string.Create(CultureInfo.InvariantCulture, $"subfile,,start,{segment.Start},end,{segment.Start + segment.Size},,:{input}");
    }

    private static string Escape(string value)
        => value.Replace("'", @"'\''", StringComparison.Ordinal);

    // The file may be in use by a running stream, so it must never be seen half written
    private static void WriteIfChanged(string path, string content)
    {
        if (File.Exists(path) && string.Equals(File.ReadAllText(path), content, StringComparison.Ordinal))
        {
            return;
        }

        var temporaryPath = path + "." + Path.GetRandomFileName();
        File.WriteAllText(temporaryPath, content);
        File.Move(temporaryPath, path, true);
    }
}
