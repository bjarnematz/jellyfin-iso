using System.Linq;
using Emby.Server.Implementations.Library;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library;

public class MusicMixArrangerTests
{
    [Fact]
    public void Arrange_ManyArtists_KeepsDistanceBetweenSongsOfAnArtist()
    {
        // The first ten ranks all belong to one artist.
        var songs = Enumerable.Repeat("a", 10).Concat("bcdefghijklmnopqrstuvwxyz".Select(i => i.ToString())).ToList();

        var result = MusicMixArranger.Arrange(songs, i => i, 20);

        Assert.Equal(20, result.Count);
        Assert.Equal("a", result[0]);
        for (var i = 0; i < result.Count - 4; i++)
        {
            Assert.Equal(5, result.Skip(i).Take(5).Distinct().Count());
        }
    }

    [Fact]
    public void Arrange_SingleArtist_KeepsAllSongs()
        => Assert.Equal([1, 2, 3], MusicMixArranger.Arrange([1, 2, 3], _ => "a", 200));

    [Fact]
    public void Arrange_UnknownArtists_KeepsRanking()
        => Assert.Equal([1, 2, 3], MusicMixArranger.Arrange([1, 2, 3], _ => string.Empty, 200));
}
