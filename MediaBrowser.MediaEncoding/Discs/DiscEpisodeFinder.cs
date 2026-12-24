using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// Finds the episodes of a series on a disc.
/// </summary>
/// <remarks>
/// Discs don't tell which titles are episodes. They are recognized as the largest group of titles
/// with a similar run time and the same audio languages.
/// </remarks>
public class DiscEpisodeFinder : IDiscEpisodeFinder
{
    private const double LengthTolerance = 0.2;

    // Titles often share a short cell at the end, and playlists share intros
    private static readonly TimeSpan _minPartLength = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan _minEpisodeLength = TimeSpan.FromMinutes(2);

    private readonly ILogger<DiscEpisodeFinder> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscEpisodeFinder"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public DiscEpisodeFinder(ILogger<DiscEpisodeFinder> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public IReadOnlyList<DiscEpisode> GetEpisodes(string path)
    {
        try
        {
            var titles = DvdReader.ReadTitles(path);
            if (titles.Count == 0)
            {
                titles = BlurayReader.ReadTitles(path);
            }

            var episodes = SelectEpisodes(titles);
            _logger.LogDebug("Found {Count} episodes in {TitleCount} titles of disc {Path}", episodes.Count, titles.Count, path);
            return episodes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentOutOfRangeException)
        {
            _logger.LogError(ex, "Error reading disc {Path}", path);
            return [];
        }
    }

    /// <summary>
    /// Selects the titles which are episodes.
    /// </summary>
    /// <param name="titles">All titles of the disc.</param>
    /// <returns>The episodes in the order of the disc.</returns>
    internal static IReadOnlyList<DiscEpisode> SelectEpisodes(IReadOnlyList<DiscTitle> titles)
    {
        var candidates = titles
            .Where(t => t.Duration >= _minEpisodeLength && !BlurayReader.IsLoop(t))
            .Select(t => new Candidate(t, GetLanguages(t), GetParts(t)))
            .ToList();

        // The same video can have several titles, for example one with only the commentary
        var unique = new List<Candidate>();
        foreach (var candidate in candidates.OrderByDescending(c => c.Languages.Count).ThenBy(c => c.Title.Number))
        {
            if (!unique.Exists(u => Contains(u, candidate) && Contains(candidate, u)))
            {
                unique.Add(candidate);
            }
        }

        var remaining = unique.Where(c => !IsPlayAll(c, unique)).ToList();

        var best = new List<DiscEpisode>();
        var bestWeight = 0.0;
        foreach (var reference in remaining)
        {
            var similar = remaining.Where(c => c.Languages.SetEquals(reference.Languages)).ToList();
            var group = similar
                .Where(c => IsSimilarLength(c.Title, reference.Title, 1))
                .ToList();

            // A single long title is more likely a bonus feature than the only episode
            var weight = group.Sum(c => c.Title.Duration.TotalSeconds) * (group.Count > 1 ? 2 : 1);
            if (weight <= bestWeight)
            {
                continue;
            }

            var isSeries = group.Count > 1;
            bestWeight = weight;
            best = similar
                .Select(c => (c.Title.Number, Count: group.Contains(c) ? 1 : isSeries && IsSimilarLength(c.Title, reference.Title, 2) ? 2 : 0))
                .Where(c => c.Count > 0)
                .OrderBy(c => c.Number)
                .Select(c => new DiscEpisode(c.Number, c.Count))
                .ToList();
        }

        return best;
    }

    private static bool IsSimilarLength(DiscTitle title, DiscTitle reference, int factor)
        => Math.Abs((title.Duration / factor / reference.Duration) - 1) <= LengthTolerance;

    private static HashSet<string> GetLanguages(DiscTitle title)
        => title.Streams
            .Where(s => s.IsAudio && s.Title is null)
            .Select(s => s.Language ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);

    private static List<Part> GetParts(DiscTitle title)
        => title.Segments
            .Where(s => s.Duration >= _minPartLength)
            .Select(s => s.IsWholeFile
                ? new Part(s.Files[0], s.InPoint?.Ticks ?? 0, s.OutPoint?.Ticks ?? long.MaxValue, s.Duration)
                : new Part(s.Files[0], s.Start, s.Start + s.Size, s.Duration))
            .ToList();

    private static bool Contains(Candidate outer, Candidate inner)
        => inner.Parts.TrueForAll(i => outer.Parts.Exists(o => IsInside(i, o)));

    private static bool IsInside(Part inner, Part outer)
        => string.Equals(inner.File, outer.File, StringComparison.Ordinal) && inner.Start >= outer.Start && inner.End <= outer.End;

    // Episodes may share an intro or credits, but not most of their video
    private static bool Overlaps(Candidate first, Candidate second)
    {
        var shared = first.Parts
            .Where(f => second.Parts.Exists(s =>
                string.Equals(f.File, s.File, StringComparison.Ordinal) && f.Start < s.End && s.Start < f.End))
            .Sum(f => f.Duration.TotalSeconds);
        return shared > Math.Min(first.Title.Duration.TotalSeconds, second.Title.Duration.TotalSeconds) / 2;
    }

    // Such a title consists of the video of several other titles
    private static bool IsPlayAll(Candidate candidate, List<Candidate> all)
    {
        var contents = new List<Candidate>();
        foreach (var other in all.Where(o => o != candidate && Contains(candidate, o)).OrderBy(o => o.Title.Duration))
        {
            if (!contents.Exists(c => Overlaps(c, other)))
            {
                contents.Add(other);
            }
        }

        return contents.Count > 1
            && contents.Sum(c => c.Title.Duration.TotalSeconds) >= candidate.Title.Duration.TotalSeconds * 0.9;
    }

    private sealed record Candidate(DiscTitle Title, HashSet<string> Languages, List<Part> Parts);

    private readonly record struct Part(string File, long Start, long End, TimeSpan Duration);
}
