using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Extensions;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// Finds out which movie or series is on a disc.
/// </summary>
public class TitleMatcher
{
    // PAL DVDs play movies with 25 instead of 24 pictures per second
    private const double PalSpeed = 24.0 / 25;
    private const double RunTimeTolerance = 0.025;

    private const int MinWordCount = 2;

    private static readonly TimeSpan _minRunTimeTolerance = TimeSpan.FromMinutes(2);

    private readonly ITitleLookup _lookup;

    /// <summary>
    /// Initializes a new instance of the <see cref="TitleMatcher"/> class.
    /// </summary>
    /// <param name="lookup">The search.</param>
    public TitleMatcher(ITitleLookup lookup)
    {
        _lookup = lookup;
    }

    /// <summary>
    /// Searches for the title of a disc.
    /// </summary>
    /// <param name="names">The names of the disc, the most reliable one first.</param>
    /// <param name="runTime">The run time of the main title.</param>
    /// <param name="isSeries">Whether the disc belongs to a series.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The candidates, the most likely one first.</returns>
    public async Task<IReadOnlyList<TitleCandidate>> FindAsync(
        IReadOnlyList<DiscName> names, TimeSpan runTime, bool isSeries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);

        var candidates = new Dictionary<int, (TitleCandidate Candidate, bool IsSameName, int Score)>();
        foreach (var name in names.Where(n => n.Title.Length > 0).DistinctBy(n => Normalize(n.Title)))
        {
            var results = await _lookup.SearchAsync(name.Title, name.Year, isSeries, cancellationToken).ConfigureAwait(false);
            if (results.Count == 0 && name.Year is not null)
            {
                results = await _lookup.SearchAsync(name.Title, null, isSeries, cancellationToken).ConfigureAwait(false);
            }

            foreach (var result in results)
            {
                var isSameName = Normalize(result.Name) == Normalize(name.Title) || Normalize(result.OriginalName) == Normalize(name.Title);
                var isSameYear = name.Year is not null && result.Year is not null && Math.Abs(result.Year.Value - name.Year.Value) <= 1;
                var isRunTimeMatch = !isSeries && IsRunTimeMatch(result.RunTime, runTime);
                var score = (isSameName ? 4 : 0) + (isRunTimeMatch ? 3 : 0) + (isSameYear ? 2 : 0);
                if (!candidates.TryGetValue(result.TmdbId, out var known) || known.Score < score)
                {
                    candidates[result.TmdbId] = (
                        result with
                        {
                            IsRunTimeMatch = isRunTimeMatch,
                            IsCertain = isSeries ? isSameName && isSameYear : isRunTimeMatch && (isSameName || isSameYear)
                        },
                        isSameName,
                        score);
                }
            }
        }

        if (candidates.Count == 0)
        {
            foreach (var result in await FindByStartAsync(names, isSeries, cancellationToken).ConfigureAwait(false))
            {
                candidates.TryAdd(result.TmdbId, (result with { IsRunTimeMatch = !isSeries && IsRunTimeMatch(result.RunTime, runTime) }, false, 0));
            }
        }

        // The search returns the most popular titles first, the sort keeps this order
        var sorted = candidates.Values.OrderByDescending(c => c.Score).ToList();
        if (sorted.Count == 0)
        {
            return [];
        }

        // Remakes and sequels: only one title can be the right one
        var isUnique = sorted.Count == 1 || sorted[0].Score > sorted[1].Score;
        return sorted.Select((c, i) => c.Candidate with { IsCertain = i == 0 && isUnique && c.Candidate.IsCertain }).ToList();
    }

    // Boxes often add something to the title, like "Classic Collection 1". Such a result is never certain.
    private async Task<IReadOnlyList<TitleCandidate>> FindByStartAsync(IReadOnlyList<DiscName> names, bool isSeries, CancellationToken cancellationToken)
    {
        foreach (var name in names)
        {
            var words = name.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var count = words.Length - 1; count >= MinWordCount; count--)
            {
                var results = await _lookup.SearchAsync(string.Join(' ', words.Take(count)), null, isSeries, cancellationToken).ConfigureAwait(false);
                if (results.Count > 0)
                {
                    return results;
                }
            }
        }

        return [];
    }

    private static bool IsRunTimeMatch(TimeSpan? expected, TimeSpan actual)
        => expected is not null && (IsClose(expected.Value, actual) || IsClose(expected.Value * PalSpeed, actual));

    private static bool IsClose(TimeSpan expected, TimeSpan actual)
    {
        var tolerance = expected * RunTimeTolerance;
        return (expected - actual).Duration() <= (tolerance > _minRunTimeTolerance ? tolerance : _minRunTimeTolerance);
    }

    private static string Normalize(string? name)
        => name is null
            ? string.Empty
            : string.Concat(name.Replace("ß", "ss", StringComparison.Ordinal).RemoveDiacritics().Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
