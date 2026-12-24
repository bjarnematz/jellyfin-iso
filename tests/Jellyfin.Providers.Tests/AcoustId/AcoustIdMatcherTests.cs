using MediaBrowser.Controller.Providers;
using MediaBrowser.Providers.Plugins.AcoustId;
using MediaBrowser.Providers.Plugins.AcoustId.Api;
using Xunit;

namespace Jellyfin.Providers.Tests.AcoustId;

public class AcoustIdMatcherTests
{
    [Fact]
    public void FindMatch_SeveralTitles_TitleOfFile()
        => Assert.Equal("2", FindMatch("Under Pressure", 0.95, ("1", "Wrong Upload", 50), ("2", "Under Pressure", 5)));

    [Fact]
    public void FindMatch_PlaceholderAndOneTitle_Match()
        => Assert.Equal("1", FindMatch("Track 01", 0.95, ("1", "Under Pressure", 50), ("2", "Under Pressure (Remastered)", 5)));

    [Fact]
    public void FindMatch_PlaceholderAndSeveralTitles_NoMatch()
        => Assert.Null(FindMatch("Track 01", 0.95, ("1", "Under Pressure", 50), ("2", "Killer Queen", 5)));

    [Fact]
    public void FindMatch_LowScore_NoMatch()
        => Assert.Null(FindMatch("Under Pressure", 0.5, ("1", "Under Pressure", 50)));

    private static string? FindMatch(string name, double score, params (string Id, string Title, int Sources)[] recordings)
    {
        var result = new AcoustIdResult("x", score, System.Array.ConvertAll(recordings, i => new AcoustIdRecording(i.Id, i.Title, null, i.Sources)));
        return AcoustIdMatcher.FindMatch(new SongInfo { Name = name }, [result]).Match?.Id;
    }
}
