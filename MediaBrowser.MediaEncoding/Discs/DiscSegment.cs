using System;
using System.Collections.Generic;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// A part of a title with continuous timestamps.
/// </summary>
/// <param name="Files">The files which hold the data, read as if they were one file.</param>
/// <param name="Start">The offset of the first byte.</param>
/// <param name="Size">The number of bytes.</param>
/// <param name="Duration">The playback duration.</param>
internal sealed record DiscSegment(IReadOnlyList<string> Files, long Start, long Size, TimeSpan Duration)
{
    /// <summary>
    /// Gets a value indicating whether the segment covers its files from the first to the last byte.
    /// </summary>
    public bool IsWholeFile { get; init; }

    /// <summary>
    /// Gets the timestamp at which playback starts, or <c>null</c> to start at the beginning.
    /// </summary>
    public TimeSpan? InPoint { get; init; }

    /// <summary>
    /// Gets the timestamp at which playback stops, or <c>null</c> to play to the end.
    /// </summary>
    public TimeSpan? OutPoint { get; init; }
}
