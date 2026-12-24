using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// A disc which waits to be sorted into the library.
/// </summary>
/// <param name="Path">The path to the image or folder.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="IsReady">Whether the disc is complete.</param>
/// <param name="Status">Why the disc isn't ready.</param>
public record InboxDisc(string Path, long Size, bool IsReady, string? Status)
{
    /// <summary>
    /// Gets a value indicating whether the disc is a Blu-ray instead of a DVD.
    /// </summary>
    public bool IsBluray { get; init; }

    /// <summary>
    /// Gets a value indicating whether the disc looks like a part of a series.
    /// </summary>
    public bool IsSeries { get; init; }

    /// <summary>
    /// Gets the run time of the main title.
    /// </summary>
    public TimeSpan RunTime { get; init; }

    /// <summary>
    /// Gets the number of episodes.
    /// </summary>
    public int EpisodeCount { get; init; }

    /// <summary>
    /// Gets the languages of the audio tracks.
    /// </summary>
    public IReadOnlyList<string> AudioLanguages { get; init; } = [];

    /// <summary>
    /// Gets the languages of the subtitles.
    /// </summary>
    public IReadOnlyList<string> SubtitleLanguages { get; init; } = [];

    /// <summary>
    /// Gets what the names tell, the one of the file first and the one of the disc itself second.
    /// </summary>
    public IReadOnlyList<DiscName> Names { get; init; } = [];
}
