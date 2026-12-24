using System;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Providers.Plugins.Audnexus;
using MediaBrowser.Providers.Plugins.Audnexus.Api;
using Xunit;

namespace Jellyfin.Providers.Tests.Audnexus;

public class AudibleMatcherTests
{
    [Theory]
    [InlineData("Die drei ??? und der Super-Papagei")]
    [InlineData("Folge 1: Der Super-Papagei")]
    [InlineData("Der Super-Papagei. Die drei ??? 1")]
    public void FindMatch_Episode_Certain(string title)
        => Assert.Equal("1", FindEpisode(title, "1").Match);

    [Fact]
    public void FindMatch_OtherNumber_NotCertain()
        => Assert.Equal((null, 1), FindEpisode("Die drei ??? und der Super-Papagei", "12"));

    [Theory]
    [InlineData("Autor", 600, true)]
    [InlineData("Autor", 200, false)] // Abridged
    [InlineData("Jemand anderes", 600, false)]
    public void FindMatch_Book_AuthorAndDurationHaveToMatch(string author, int minutes, bool isCertain)
    {
        var info = new SongInfo { Name = "Buch", AlbumArtists = ["Autor"], RunTimeTicks = TimeSpan.FromMinutes(605).Ticks };
        var product = new AudibleProduct("1", "Buch", null, [new AudnexusName(author)], null, minutes, null, null);

        var (match, candidates) = AudibleMatcher.FindMatch(info, [product]);

        Assert.Equal(isCertain, match is not null);
        Assert.Equal(isCertain ? 0 : 1, candidates.Count);
    }

    private static (string? Match, int Candidates) FindEpisode(string title, string sequence)
    {
        var info = new SongInfo { Name = "und der Super-Papagei", SeriesName = "Die drei Fragezeichen", IndexNumber = 1 };
        var product = new AudibleProduct("1", title, null, [new AudnexusName("Robert Arthur")], [new AudibleSeries("Die drei ???", sequence)], 50, null, null);
        var (match, candidates) = AudibleMatcher.FindMatch(info, [product]);
        return (match?.Asin, candidates.Count);
    }
}
