using System;
using System.Collections.Generic;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// A playable title of a DVD or a playlist of a Blu-ray.
/// </summary>
/// <param name="Number">The DVD title number or the Blu-ray playlist number.</param>
/// <param name="Segments">The parts of the title in playback order.</param>
/// <param name="Streams">The streams which the disc announces for the title.</param>
/// <param name="Chapters">The start of every chapter.</param>
internal sealed record DiscTitle(
    int Number,
    IReadOnlyList<DiscSegment> Segments,
    IReadOnlyList<DiscStream> Streams,
    IReadOnlyList<TimeSpan> Chapters)
{
    /// <summary>
    /// Gets a value indicating whether the title stops at its last picture until the viewer does something.
    /// </summary>
    public bool HasEndlessStill { get; init; }

    /// <summary>
    /// Gets the run time of the title.
    /// </summary>
    public TimeSpan Duration
    {
        get
        {
            var duration = TimeSpan.Zero;
            foreach (var segment in Segments)
            {
                duration += segment.Duration;
            }

            return duration;
        }
    }

    /// <summary>
    /// Gets the size of the title in bytes.
    /// </summary>
    public long Size
    {
        get
        {
            var size = 0L;
            foreach (var segment in Segments)
            {
                size += segment.Size;
            }

            return size;
        }
    }
}
