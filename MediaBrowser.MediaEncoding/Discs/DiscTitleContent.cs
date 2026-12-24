using System;
using System.Collections.Generic;
using System.Linq;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// The content of a title, used to find out which titles of a disc share their video.
/// </summary>
internal sealed class DiscTitleContent
{
    // Titles often share a short cell at the end, and playlists share intros
    private static readonly TimeSpan _minPartLength = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscTitleContent"/> class.
    /// </summary>
    /// <param name="title">The title.</param>
    public DiscTitleContent(DiscTitle title)
    {
        Title = title;
        Duration = title.Duration;
        Languages = title.Streams
            .Where(s => s.IsAudio && s.Title is null)
            .Select(s => s.Language ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
        Parts = title.Segments
            .Where(s => s.Duration >= _minPartLength)
            .Select(s => s.IsWholeFile
                ? new Part(s.Files[0], s.InPoint?.Ticks ?? 0, s.OutPoint?.Ticks ?? long.MaxValue, s.Duration)
                : new Part(s.Files[0], s.Start, s.Start + s.Size, s.Duration))
            .ToList();
    }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public DiscTitle Title { get; }

    /// <summary>
    /// Gets the run time of the title.
    /// </summary>
    public TimeSpan Duration { get; }

    /// <summary>
    /// Gets the languages of the audio tracks, without commentary.
    /// </summary>
    public HashSet<string> Languages { get; }

    /// <summary>
    /// Gets the parts of the title which are long enough to be compared.
    /// </summary>
    public List<Part> Parts { get; }

    /// <summary>
    /// Checks whether both titles play the same video.
    /// </summary>
    /// <param name="other">The other title.</param>
    /// <returns><c>true</c> if the video is the same.</returns>
    public bool IsSameAs(DiscTitleContent other)
        => Contains(other) && other.Contains(this);

    /// <summary>
    /// Checks whether most of the shorter title is part of the other one.
    /// </summary>
    /// <param name="other">The other title.</param>
    /// <returns><c>true</c> if the titles share more than an intro or credits.</returns>
    public bool Overlaps(DiscTitleContent other)
    {
        var shared = Parts
            .Where(p => other.Parts.Exists(o =>
                string.Equals(p.File, o.File, StringComparison.Ordinal) && p.Start < o.End && o.Start < p.End))
            .Sum(p => p.Duration.TotalSeconds);
        return shared > Math.Min(Duration.TotalSeconds, other.Duration.TotalSeconds) / 2;
    }

    /// <summary>
    /// Checks whether the title consists of the video of several other titles.
    /// </summary>
    /// <param name="all">The titles of the disc.</param>
    /// <returns><c>true</c> if the title plays other titles one after another.</returns>
    public bool IsPlayAll(IReadOnlyList<DiscTitleContent> all)
    {
        var contents = new List<DiscTitleContent>();
        foreach (var other in all.Where(o => o != this && Contains(o)).OrderBy(o => o.Duration))
        {
            if (!contents.Exists(c => c.Overlaps(other)))
            {
                contents.Add(other);
            }
        }

        return contents.Count > 1
            && contents.Sum(c => c.Duration.TotalSeconds) >= Duration.TotalSeconds * 0.9;
    }

    private bool Contains(DiscTitleContent inner)
        => inner.Parts.TrueForAll(i => Parts.Exists(o =>
            string.Equals(i.File, o.File, StringComparison.Ordinal) && i.Start >= o.Start && i.End <= o.End));

    /// <summary>
    /// A continuous part of the video.
    /// </summary>
    /// <param name="File">The file.</param>
    /// <param name="Start">The first position, in bytes or in ticks.</param>
    /// <param name="End">The last position, in the same unit.</param>
    /// <param name="Duration">The playback duration.</param>
    internal readonly record struct Part(string File, long Start, long End, TimeSpan Duration);
}
