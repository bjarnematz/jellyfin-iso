using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Providers.Matching;
using MediaBrowser.Providers.Plugins.Audnexus.Api;

namespace MediaBrowser.Providers.Plugins.Audnexus;

/// <summary>
/// Decides whether an audiobook from the Audible catalog is the one of the user.
/// </summary>
public static partial class AudibleMatcher
{
    private const double MinCertainTitle = 0.85;
    private const double MinPossibleTitle = 0.6;
    private const double MinName = 0.8;

    /// <summary>
    /// Finds the best audiobook.
    /// </summary>
    /// <param name="info">The data of the user's audiobook.</param>
    /// <param name="products">The search results.</param>
    /// <returns>The certain match, and the possible matches if there is no certain one.</returns>
    public static (AudibleProduct? Match, IReadOnlyList<MatchCandidate> Candidates) FindMatch(SongInfo info, IReadOnlyList<AudibleProduct> products)
    {
        var rated = products
            .Select(i => (Product: i, Rating: Rate(info, i)))
            .Where(i => i.Rating.Score >= MinPossibleTitle)
            .OrderByDescending(i => i.Rating.IsCertain)
            .ThenByDescending(i => i.Rating.Score)
            .ToList();

        if (rated.Count > 0 && rated[0].Rating.IsCertain)
        {
            return (rated[0].Product, []);
        }

        return (null, rated.Take(5).Select(i => new MatchCandidate(i.Product.Asin, GetDescription(i.Product), Math.Round(i.Rating.Score, 2))).ToList());
    }

    /// <summary>
    /// Reads the number of a book from a text such as "Folge 12" or "2, Dramatized Adaptation".
    /// </summary>
    /// <param name="sequence">The text.</param>
    /// <returns>The number, or <c>null</c> if there is none.</returns>
    public static int? GetNumber(string? sequence)
        => sequence is not null && NumberRegex().Match(sequence) is { Success: true } match
            && int.TryParse(match.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static (double Score, bool IsCertain) Rate(SongInfo info, AudibleProduct product)
    {
        var titles = GetTitles(product).Select(RemoveLeadingArticle).ToList();
        string[] names = string.IsNullOrEmpty(info.SeriesName) ? [info.Name] : [info.Name, $"{info.SeriesName} {info.Name}"];
        var titleScore = names.Max(i => titles.Max(j => TitleMatcher.GetSimilarity(RemoveLeadingArticle(i), j)));

        var authors = info.AlbumArtists.Concat(info.Artists).Where(i => !string.IsNullOrEmpty(i)).ToList();
        var isSameAuthor = product.Authors?.Any(i => authors.Any(j => TitleMatcher.GetSimilarity(i.Name, j) >= MinName)) ?? false;

        var series = string.IsNullOrEmpty(info.SeriesName)
            ? null
            : product.Series?.FirstOrDefault(i => TitleMatcher.GetSimilarity(i.Title, info.SeriesName) >= MinName);
        var number = GetNumber(series?.Sequence);
        var isOtherNumber = number.HasValue && info.IndexNumber.HasValue && number != info.IndexNumber;
        var isSameNumber = number.HasValue && number == info.IndexNumber;

        // Different editions have different announcements and pauses, but an abridged book is much shorter
        var runTimeTicks = product.RuntimeMinutes * TimeSpan.TicksPerMinute;
        var tolerance = TimeSpan.FromTicks((info.RunTimeTicks ?? 0) / 20) + TimeSpan.FromMinutes(1);
        var isSameDuration = TitleMatcher.IsSameDuration(info.RunTimeTicks, runTimeTicks, tolerance);

        var score = titleScore
            + (isSameDuration is true ? 0.05 : 0)
            + (isSameAuthor ? 0.05 : 0)
            + (isSameNumber ? 0.1 : 0)
            - (isOtherNumber ? 0.2 : 0)
            - (isSameDuration is false ? 0.1 : 0);
        var isCertain = titleScore >= MinCertainTitle
            && !isOtherNumber
            && isSameDuration is not false
            && (isSameAuthor || series is not null || (isSameDuration is true && authors.Count == 0));

        return (Math.Clamp(score, 0, 1), isCertain);
    }

    private static IEnumerable<string> GetTitles(AudibleProduct product)
    {
        yield return product.Title!;

        // Titles can contain the series, such as "Folge 1: Der Super-Papagei" or "Der Super-Papagei. Die drei ??? 1"
        foreach (var part in SeparatorRegex().Split(TitleMatcher.RemoveAdditions(product.Title!)))
        {
            if (part.Length > 0)
            {
                yield return part;
            }
        }

        if (!string.IsNullOrEmpty(product.Subtitle))
        {
            yield return $"{product.Title} {product.Subtitle}";
        }
    }

    private static string RemoveLeadingArticle(string? title)
        => LeadingArticleRegex().Replace(title ?? string.Empty, string.Empty);

    private static string GetDescription(AudibleProduct product)
    {
        var author = string.Join(", ", product.Authors?.Select(i => i.Name) ?? []);
        var series = product.Series?.FirstOrDefault();
        return $"{product.Title} | {author} | {series?.Title} {series?.Sequence} | {product.RuntimeMinutes} min | {product.ReleaseDate}";
    }

    [GeneratedRegex(@"\s*[:|]\s+|\.\s+|\s+[-–—]\s+")]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(@"^\s*(und\s+|and\s+)?(der|die|das|den|dem|the)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingArticleRegex();

    [GeneratedRegex(@"\d{1,5}")]
    private static partial Regex NumberRegex();
}
