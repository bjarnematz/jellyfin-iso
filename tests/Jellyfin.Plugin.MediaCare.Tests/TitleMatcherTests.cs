using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.MediaCare.Inbox;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.MediaCare.Tests;

public class TitleMatcherTests
{
    private readonly Mock<ITitleLookup> _lookup = new();

    [Theory]
    [InlineData(143, true)]
    [InlineData(137, true)]
    [InlineData(120, false)]
    public async Task FindAsync_Movie_ComparesRunTime(int minutes, bool expected)
    {
        Setup("Aquaman", 2018, CreateMovie(1, "Aquaman", 2018, 143), CreateMovie(2, "Aquaman: Das Making-of", 2018, 30));

        var result = await FindAsync(minutes, false, new DiscName("Aquaman", 2018, null, null));

        Assert.Equal([1, 2], result.Select(r => r.TmdbId));
        Assert.Equal(expected, result[0].IsRunTimeMatch);
        Assert.Equal(expected, result[0].IsCertain);
        Assert.False(result[1].IsCertain);
    }

    [Fact]
    public async Task FindAsync_RemakesOfSameLength_AreUncertain()
    {
        Setup("Psycho", null, CreateMovie(1, "Psycho", 1960, 109), CreateMovie(2, "Psycho", 1998, 108));

        var result = await FindAsync(105, false, new DiscName("Psycho", null, null, null));

        Assert.All(result, r => Assert.True(r.IsRunTimeMatch));
        Assert.All(result, r => Assert.False(r.IsCertain));
    }

    [Fact]
    public async Task FindAsync_UnknownFileName_UsesNameOfDisc()
    {
        Setup("Das Schloss im Himmel", null, CreateMovie(1, "Das Schloß im Himmel", 1986, 124));

        var result = await FindAsync(125, false, new DiscName("title00", null, null, null), new DiscName("Das Schloss im Himmel", null, null, null));

        Assert.True(Assert.Single(result).IsCertain);
    }

    [Fact]
    public async Task FindAsync_WrongYear_SearchesWithoutYear()
    {
        Setup("Mammutland", null, new TitleCandidate(5, "Mammutland", null, 2005, null, null));

        var result = await FindAsync(25, true, new DiscName("Mammutland", 2002, null, 1));

        Assert.False(Assert.Single(result).IsCertain);
    }

    [Fact]
    public async Task FindAsync_NameWithAddition_SearchesForStartOfName()
    {
        Setup("Tom und Jerry", null, new TitleCandidate(6, "Tom und Jerry", null, 1940, null, null));

        var result = await FindAsync(8, true, new DiscName("Tom und Jerry Classic Collection 1", null, null, null));

        Assert.False(Assert.Single(result).IsCertain);
    }

    private static TitleCandidate CreateMovie(int id, string name, int year, int minutes)
        => new(id, name, null, year, TimeSpan.FromMinutes(minutes), null);

    private void Setup(string name, int? year, params TitleCandidate[] results)
    {
        _lookup.Setup(l => l.SearchAsync(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _lookup.Setup(l => l.SearchAsync(name, year, It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(results);
    }

    private Task<IReadOnlyList<TitleCandidate>> FindAsync(int minutes, bool isSeries, params DiscName[] names)
        => new TitleMatcher(_lookup.Object).FindAsync(names, TimeSpan.FromMinutes(minutes), isSeries, TestContext.Current.CancellationToken);
}
