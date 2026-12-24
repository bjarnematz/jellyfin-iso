using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// What the name of a disc tells about it.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Year">The year.</param>
/// <param name="Season">The number of the season.</param>
/// <param name="Disc">The number of the disc.</param>
public partial record DiscName(string Title, int? Year, int? Season, int? Disc)
{
    /// <summary>
    /// Reads names like "Familie Feuerstein (1960) Staffel 2 Disk 1" or "FEUERSTEIN_S2_D1".
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The parts of the name.</returns>
    public static DiscName Parse(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        name = name.Replace('_', ' ');
        if (!name.Contains(' ', StringComparison.Ordinal))
        {
            name = name.Replace('.', ' ');
        }

        var year = YearRegex().Match(name);
        var season = SeasonRegex().Match(name);
        var disc = DiscRegex().Match(name);

        // The title comes first, everything behind it describes the disc
        var end = new[] { year, season, disc }.Where(m => m.Success && m.Index > 0).Select(m => m.Index).DefaultIfEmpty(name.Length).Min();
        return new DiscName(
            WhitespaceRegex().Replace(name[..end], " ").Trim(' ', '-', '[', '(', ',', '.'),
            GetNumber(year),
            GetNumber(season),
            GetNumber(disc));
    }

    private static int? GetNumber(Match match)
        => match.Success ? int.Parse(match.Groups["number"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"[(\[](?<number>(?:19|20)\d{2})[)\]]")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"(?<![\p{L}\d])(?:S|(?:Season|Staffel)[ ._-]*)(?<number>\d{1,2})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonRegex();

    [GeneratedRegex(@"(?:(?<![\p{L}\d])(?:D|(?:DVD|Dis[ck]|CD|BD|Blu-?ray)[ ._-]*)|(?<=S\d{1,2})D)(?<number>\d{1,2})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiscRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
