using MediaBrowser.Providers.Matching;
using Xunit;

namespace Jellyfin.Providers.Tests.Matching;

public class TitleMatcherTests
{
    [Theory]
    [InlineData("Die drei ??? und der Super-Papagei", "Die drei Fragezeichen und der Super Papagei")]
    [InlineData("Déjà Vu", "deja vu")]
    [InlineData("Don't Stop", "Dont Stop")]
    [InlineData("Simon & Garfunkel", "Simon and Garfunkel")]
    [InlineData("+", "+")]
    public void GetSimilarity_SameTitle_One(string first, string second)
        => Assert.Equal(1, TitleMatcher.GetSimilarity(first, second));

    [Theory]
    [InlineData("Yesterday", "Yesterday Once More")]
    [InlineData("Der Hellseher", "Das leere Grab")]
    [InlineData("Song", null)]
    public void GetSimilarity_OtherTitle_Low(string first, string? second)
        => Assert.InRange(TitleMatcher.GetSimilarity(first, second), 0, 0.7);

    [Theory]
    [InlineData("Song (Remastered 2009)", "Song")]
    [InlineData("Buch [Ungekürzt] (Band 1)", "Buch")]
    [InlineData("(What)", "(What)")]
    public void RemoveAdditions_Brackets_Removed(string title, string expected)
        => Assert.Equal(expected, TitleMatcher.RemoveAdditions(title));
}
