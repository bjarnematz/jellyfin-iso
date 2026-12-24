using System.Linq;
using Jellyfin.Plugin.MediaCare.Search;
using Xunit;

namespace Jellyfin.Plugin.MediaCare.Tests;

public class FuzzyMatcherTests
{
    [Theory]
    [InlineData("Aquamann", "Aquaman")]
    [InlineData("aqauman", "Aquaman")]
    [InlineData("Akuaman", "Aquaman: Lost Kingdom")]
    [InlineData("Lostkingdom", "Lost Kingdom")]
    [InlineData("Schloß im Himel", "Das Schloss im Himmel")]
    [InlineData("Der Mondbaer", "Der Mondbär")]
    [InlineData("Wicki und die", "Wickie und die starken Männer")]
    [InlineData("Feuersetin", "Familie Feuerstein")]
    [InlineData("Feuersei", "Familie Feuerstein")]
    [InlineData("Spider-Man", "Spiderman")]
    public void GetSimilarity_TypingError_Matches(string term, string title)
        => Assert.InRange(GetSimilarity(term, title), 0.01f, 1f);

    [Theory]
    [InlineData("Aquaman", "Batman")]
    [InlineData("Star", "Der Stau")]
    [InlineData("Red", "Rad")]
    [InlineData("Alice im Wunderland", "Alice")]
    [InlineData("xyz", "Aquaman")]
    [InlineData("!?", "Aquaman")]
    [InlineData("Aquaman", "")]
    public void GetSimilarity_OtherTitle_DoesNotMatch(string term, string title)
        => Assert.Equal(0, GetSimilarity(term, title));

    [Fact]
    public void GetSimilarity_BetterMatch_RanksHigher()
    {
        string[] titles = ["Aquarium", "Aquaman: Lost Kingdom", "Aquaman"];

        Assert.Equal("Aquaman", titles.MaxBy(t => GetSimilarity("Aquamann", t)));
    }

    [Theory]
    [InlineData("abcd", "abcd", 0)]
    [InlineData("abcd", "abdc", 1)]
    [InlineData("abcd", "abce", 1)]
    [InlineData("abcd", "abc", 1)]
    [InlineData("abcd", "xbcy", 2)]
    [InlineData("abcd", "wxyz", int.MaxValue)]
    public void GetDistance_CountsErrors(string first, string second, int expected)
        => Assert.Equal(expected, FuzzyMatcher.GetDistance(first, second, 2));

    private static float GetSimilarity(string term, string title)
        => new FuzzyMatcher(term).GetSimilarity(FuzzyMatcher.Normalize(title));
}
