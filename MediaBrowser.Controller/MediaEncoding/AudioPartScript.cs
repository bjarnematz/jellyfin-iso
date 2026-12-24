using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MediaBrowser.Model.Dto;

namespace MediaBrowser.Controller.MediaEncoding;

/// <summary>
/// Creates scripts for FFmpeg's concat demuxer, which plays the files of an audiobook as one stream.
/// </summary>
public static class AudioPartScript
{
    /// <summary>
    /// Gets the FFmpeg arguments which open an audiobook at a position.
    /// </summary>
    /// <remarks>
    /// The script starts with the file which contains the position, and the rest is skipped while decoding. FFmpeg could seek
    /// by itself, but the concat demuxer often fails to, and seeking in MP3 files is only an estimate.
    /// </remarks>
    /// <param name="parts">The files of the audiobook.</param>
    /// <param name="positionTicks">The position.</param>
    /// <param name="keepTimestamps">Whether the timestamps have to start with the position instead of zero.</param>
    /// <param name="cachePath">The path of the cache.</param>
    /// <returns>The arguments.</returns>
    public static string GetInputArguments(IReadOnlyList<AudioPart> parts, long positionTicks, bool keepTimestamps, string cachePath)
    {
        ArgumentNullException.ThrowIfNull(parts);

        var first = 0;
        var offset = positionTicks;
        while (first < parts.Count - 1 && offset >= parts[first].RunTimeTicks)
        {
            offset -= parts[first].RunTimeTicks;
            first++;
        }

        var arguments = $"-f concat -safe 0 -i \"{GetPath(parts.Skip(first).ToArray(), cachePath)}\"";
        if (offset > 0)
        {
            arguments += string.Create(CultureInfo.InvariantCulture, $" -ss {TimeSpan.FromTicks(offset).TotalSeconds:0.######}");
        }

        if (keepTimestamps && positionTicks > 0)
        {
            arguments += string.Create(CultureInfo.InvariantCulture, $" -output_ts_offset {TimeSpan.FromTicks(positionTicks).TotalSeconds:0.######}");
        }

        return arguments;
    }

    /// <summary>
    /// Creates the content of the script.
    /// </summary>
    /// <param name="parts">The files of the audiobook.</param>
    /// <returns>The script.</returns>
    public static string Create(IReadOnlyList<AudioPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        var script = new StringBuilder("ffconcat version 1.0\n");
        foreach (var part in parts)
        {
            if (part.Path.AsSpan().ContainsAny('\n', '\r'))
            {
                // A line break would end the directive and could add others
                throw new ArgumentException("The path of an audiobook must not contain line breaks: " + part.Path, nameof(parts));
            }

            script.Append("file 'file:").Append(part.Path.Replace("'", @"'\''", StringComparison.Ordinal)).Append("'\n");
        }

        return script.ToString();
    }

    /// <summary>
    /// Gets the path of the script and creates it if necessary.
    /// </summary>
    /// <param name="parts">The files of the audiobook.</param>
    /// <param name="cachePath">The path of the cache.</param>
    /// <returns>The path of the script.</returns>
    public static string GetPath(IReadOnlyList<AudioPart> parts, string cachePath)
    {
        var script = Create(parts);
        var folder = Path.Join(cachePath, "audiobooks");
        var path = Path.Join(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(script))) + ".ffconcat");
        if (File.Exists(path))
        {
            // The cache is cleaned by age
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return path;
        }

        Directory.CreateDirectory(folder);
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temporaryPath, script);
        File.Move(temporaryPath, path, true);
        return path;
    }
}
