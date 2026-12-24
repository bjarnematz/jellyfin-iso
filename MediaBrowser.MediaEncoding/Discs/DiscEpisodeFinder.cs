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
            .Select(t => new DiscTitleContent(t))
            .ToList();

        // The same video can have several titles, for example one with only the commentary
        var unique = new List<DiscTitleContent>();
        foreach (var candidate in candidates.OrderByDescending(c => c.Languages.Count).ThenBy(c => c.Title.Number))
        {
            if (!unique.Exists(u => u.IsSameAs(candidate)))
            {
                unique.Add(candidate);
            }
        }

        var remaining = unique.Where(c => !c.IsPlayAll(unique)).ToList();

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
}
