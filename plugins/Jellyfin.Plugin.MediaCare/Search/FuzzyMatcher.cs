using System;
using System.Linq;
using Jellyfin.Extensions;

namespace Jellyfin.Plugin.MediaCare.Search;

/// <summary>
/// Compares a search term with titles and tolerates typing errors.
/// </summary>
internal sealed class FuzzyMatcher
{
    private readonly string _term;
    private readonly string[] _words;
    private readonly string _joined;

    /// <summary>
    /// Initializes a new instance of the <see cref="FuzzyMatcher"/> class.
    /// </summary>
    /// <param name="searchTerm">The text the user typed.</param>
    public FuzzyMatcher(string searchTerm)
    {
        _term = Normalize(searchTerm);
        _words = _term.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _joined = string.Concat(_words);
    }

    /// <summary>
    /// Brings a text into the form in which titles are compared.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text in lower case, without punctuation and without a difference between ä, ae and a.</returns>
    public static string Normalize(string text)
        => text.GetCleanValue()
            .Replace("ß", "ss", StringComparison.Ordinal)
            .Replace("ae", "a", StringComparison.Ordinal)
            .Replace("oe", "o", StringComparison.Ordinal)
            .Replace("ue", "u", StringComparison.Ordinal);

    /// <summary>
    /// Checks whether a title contains the search term as it is.
    /// </summary>
    /// <param name="title">The normalized title.</param>
    /// <returns><c>true</c> if the title contains the term.</returns>
    public bool IsContainedIn(string title)
        => title.Contains(_term, StringComparison.Ordinal);

    /// <summary>
    /// Rates how similar a title is.
    /// </summary>
    /// <param name="title">The normalized title.</param>
    /// <returns>A value above 0 and up to 1, or 0 if the title doesn't match.</returns>
    public float GetSimilarity(string title)
    {
        if (_joined.Length == 0 || title.Length == 0)
        {
            return 0;
        }

        var titleWords = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // Missing or additional spaces, for example "spider man" and "spiderman"
        var joinedDistance = GetDistance(_joined, string.Concat(titleWords), GetMaxDistance(_joined));

        var wordDistance = 0;
        for (var i = 0; i < _words.Length && wordDistance >= 0; i++)
        {
            var word = _words[i];
            var max = GetMaxDistance(word);
            var best = titleWords.Min(t => GetDistance(word, t, max));

            // The user may still be typing the last word
            if (i == _words.Length - 1 && max > 0)
            {
                foreach (var titleWord in titleWords)
                {
                    for (var length = word.Length - 1; length <= Math.Min(word.Length + 1, titleWord.Length - 1); length++)
                    {
                        best = Math.Min(best, GetDistance(word, titleWord[..length], max));
                    }
                }
            }

            wordDistance = best > max ? -1 : wordDistance + best;
        }

        var distance = wordDistance < 0 ? joinedDistance : Math.Min(joinedDistance, wordDistance);
        if (distance == int.MaxValue)
        {
            return 0;
        }

        // Among equally similar titles, the one with the fewest other words fits best
        var coverage = Math.Min(1f, (float)_joined.Length / title.Length);
        return Math.Max(0.01f, (0.8f * (1 - ((float)distance / _joined.Length))) + (0.2f * coverage));
    }

    /// <summary>
    /// Counts the typing errors between two words: missing, additional, wrong and swapped letters.
    /// </summary>
    /// <param name="first">The first word.</param>
    /// <param name="second">The second word.</param>
    /// <param name="max">The highest number of interest.</param>
    /// <returns>The number of errors, or <see cref="int.MaxValue"/> if there are more than <paramref name="max"/>.</returns>
    internal static int GetDistance(string first, string second, int max)
    {
        if (Math.Abs(first.Length - second.Length) > max)
        {
            return int.MaxValue;
        }

        if (max == 0)
        {
            return string.Equals(first, second, StringComparison.Ordinal) ? 0 : int.MaxValue;
        }

        var beforePrevious = new int[second.Length + 1];
        var previous = Enumerable.Range(0, second.Length + 1).ToArray();
        var current = new int[second.Length + 1];
        for (var i = 1; i <= first.Length; i++)
        {
            current[0] = i;
            var rowMin = i;
            for (var j = 1; j <= second.Length; j++)
            {
                var cost = first[i - 1] == second[j - 1] ? 0 : 1;
                var value = Math.Min(Math.Min(previous[j], current[j - 1]) + 1, previous[j - 1] + cost);
                if (i > 1 && j > 1 && first[i - 1] == second[j - 2] && first[i - 2] == second[j - 1])
                {
                    value = Math.Min(value, beforePrevious[j - 2] + 1);
                }

                current[j] = value;
                rowMin = Math.Min(rowMin, value);
            }

            if (rowMin > max)
            {
                return int.MaxValue;
            }

            (beforePrevious, previous, current) = (previous, current, beforePrevious);
        }

        return previous[second.Length] <= max ? previous[second.Length] : int.MaxValue;
    }

    // In short words, a single other letter already makes another word
    private static int GetMaxDistance(string word)
        => word.Length switch
        {
            < 5 => 0,
            < 8 => 1,
            _ => 2
        };
}
