using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MediaBrowser.Providers.Matching;

/// <summary>
/// Compares titles and names from file names with those from online services.
/// </summary>
public static partial class TitleMatcher
{
    /// <summary>
    /// Gets the similarity of two texts, regardless of case, accents and punctuation.
    /// </summary>
    /// <param name="first">The first text.</param>
    /// <param name="second">The second text.</param>
    /// <returns>A value between 0 (nothing in common) and 1 (equal).</returns>
    public static double GetSimilarity(string? first, string? second)
    {
        var a = Normalize(first);
        var b = Normalize(second);
        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return 1;
        }

        var pairs = GetPairs(a);
        var count = pairs.Values.Sum();
        var otherCount = 0;
        var common = 0;
        foreach (var (pair, number) in GetPairs(b))
        {
            otherCount += number;
            common += Math.Min(number, pairs.GetValueOrDefault(pair));
        }

        // Only equal texts are a complete match, the pairs of characters can be the same in a different order
        return Math.Min(0.99, 2.0 * common / (count + otherCount));
    }

    /// <summary>
    /// Brings a text into a form which can be compared.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>Lower case letters and digits, separated by single spaces.</returns>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        text = text.Replace("???", " Fragezeichen ", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal)
            .Replace("&", " und ", StringComparison.Ordinal);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c is not '\'' and not '’')
            {
                builder.Append(' ');
            }
        }

        var words = builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(i => i is "and" ? "und" : i);
        var result = string.Join(' ', words);

        // Names in other scripts or consisting only of symbols
        return result.Length == 0 ? text.Trim().ToLowerInvariant() : result;
    }

    /// <summary>
    /// Removes additions in brackets, such as "(Remastered 2009)" or "[Ungekürzt]".
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>The title without additions.</returns>
    public static string RemoveAdditions(string title)
    {
        var result = AdditionRegex().Replace(title, string.Empty).Trim();
        return result.Length == 0 ? title : result;
    }

    /// <summary>
    /// Determines whether two durations can belong to the same recording.
    /// </summary>
    /// <param name="first">The first duration in ticks.</param>
    /// <param name="second">The second duration in ticks.</param>
    /// <param name="tolerance">The allowed difference.</param>
    /// <returns><c>null</c> if a duration is unknown.</returns>
    public static bool? IsSameDuration(long? first, long? second, TimeSpan tolerance)
        => first is null or <= 0 || second is null or <= 0 ? null : Math.Abs(first.Value - second.Value) <= tolerance.Ticks;

    private static Dictionary<(char First, char Second), int> GetPairs(string text)
    {
        var pairs = new Dictionary<(char, char), int>();
        text = $" {text} ";
        for (var i = 1; i < text.Length; i++)
        {
            var pair = (text[i - 1], text[i]);
            pairs[pair] = pairs.GetValueOrDefault(pair) + 1;
        }

        return pairs;
    }

    [GeneratedRegex(@"\s*(\([^()]*\)|\[[^\[\]]*\])")]
    private static partial Regex AdditionRegex();
}
