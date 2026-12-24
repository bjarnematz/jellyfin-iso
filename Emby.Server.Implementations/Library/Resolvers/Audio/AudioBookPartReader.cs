using System;
using System.Collections.Concurrent;
using ATL;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.Library.Resolvers.Audio;

/// <summary>
/// Reads the tags which are needed to group the parts of audiobooks.
/// </summary>
public class AudioBookPartReader
{
    private readonly ILogger<AudioBookPartReader> _logger;

    // Folders are resolved on every scan, so unchanged files must not be read again.
    private readonly ConcurrentDictionary<string, (long Length, DateTime Modified, AudioBookPartTags Tags)> _cache = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="AudioBookPartReader"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public AudioBookPartReader(ILogger<AudioBookPartReader> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Reads the tags of a file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The tags, which are empty if the file can't be read.</returns>
    public virtual AudioBookPartTags Read(FileSystemMetadata file)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (_cache.TryGetValue(file.FullName, out var cached)
            && cached.Length == file.Length
            && cached.Modified == file.LastWriteTimeUtc)
        {
            return cached.Tags;
        }

        AudioBookPartTags tags;
        try
        {
            var track = new Track(file.FullName);
            tags = new AudioBookPartTags(
                track.Album,
                track.DiscNumber,
                track.TrackNumber,
                track.DurationMs > 0 ? TimeSpan.FromMilliseconds(track.DurationMs) : null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Can't read the tags of {Path}", file.FullName);
            return new AudioBookPartTags();
        }

        _cache[file.FullName] = (file.Length, file.LastWriteTimeUtc, tags);
        return tags;
    }
}
