using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.MediaEncoding.Discs;
using Xunit;

namespace Jellyfin.MediaEncoding.Tests.Discs;

public class DiscEpisodeFinderTests
{
    [Fact]
    public void SelectEpisodes_PlayAllCommentaryAndLongExtras_ReturnsOnlyEpisodes()
    {
        // Structure of a real disc: title 1 plays all episodes, title 9 is title 7 with commentary,
        // title 11 is longer than an episode and plays the songs of the titles after it.
        int[] episodes = [1505, 1504, 1506, 1509, 1507, 1509];
        int[] songs = [109, 252, 216, 311, 121, 259, 189, 207];
        var titles = new List<DiscTitle>
        {
            Create(1, ["en", "de"], episodes.Select((e, i) => (i, e)).ToArray()),
            Create(2, ["en", "de"], (50, 13))
        };
        titles.AddRange(episodes.Select((e, i) => Create(i + 3, ["en", "de"], (i, e))));
        titles.Add(Create(9, [], (4, 1507)));
        titles.Add(Create(11, ["en"], songs.Select((s, i) => (i + 60, s)).ToArray()));
        titles.AddRange(songs.Select((s, i) => Create(i + 12, ["en"], (i + 60, s))));

        Assert.Equal([3, 4, 5, 6, 7, 8], Select(titles));
    }

    [Fact]
    public void SelectEpisodes_SharedEnding_ReturnsAllEpisodes()
    {
        var titles = Enumerable.Range(2, 6).Select(n => Create(n, ["de"], (n, 807), (99, 1))).ToList();
        titles.Add(Create(8, ["de"], (20, 103), (99, 1)));
        titles.Add(Create(9, ["de"], (21, 150), (99, 1)));

        Assert.Equal([2, 3, 4, 5, 6, 7], Select(titles));
    }

    [Fact]
    public void SelectEpisodes_SeveralTitlesForSameVideo_ReturnsFirstOfEach()
    {
        var titles = Enumerable.Range(0, 9).Select(n => Create(n + 1, ["de", "ja"], (n / 3, 1364))).ToList();

        Assert.Equal([1, 4, 7], Select(titles));
    }

    [Fact]
    public void SelectEpisodes_SharedIntro_DropsPlayAll()
    {
        var titles = new List<DiscTitle>
        {
            Create(1, ["en"], (0, 60), (1, 1200), (2, 1250), (3, 1220)),
            Create(2, ["en"], (0, 60), (1, 1200)),
            Create(3, ["en"], (0, 60), (2, 1250)),
            Create(4, ["en"], (0, 60), (3, 1220))
        };

        Assert.Equal([2, 3, 4], Select(titles));
    }

    [Fact]
    public void SelectEpisodes_DoubleEpisode_CountsTwice()
    {
        var titles = new List<DiscTitle>
        {
            Create(1, ["en"], (1, 5200)),
            Create(2, ["en"], (2, 2600)),
            Create(3, ["en"], (3, 2650))
        };

        Assert.Equal(
            [new DiscEpisode(1, 2), new DiscEpisode(2, 1), new DiscEpisode(3, 1)],
            DiscEpisodeFinder.SelectEpisodes(titles));
    }

    [Fact]
    public void SelectEpisodes_LongTitleWithTrailers_ReturnsLongTitle()
    {
        var titles = new List<DiscTitle>
        {
            Create(1, ["en"], (1, 130)),
            Create(2, ["en"], (2, 5400)),
            Create(3, ["en"], (3, 140))
        };

        Assert.Equal([2], Select(titles));
        Assert.Empty(DiscEpisodeFinder.SelectEpisodes([]));
    }

    private static IEnumerable<int> Select(IReadOnlyList<DiscTitle> titles)
        => DiscEpisodeFinder.SelectEpisodes(titles).Select(e => e.TitleNumber);

    private static DiscTitle Create(int number, string[] languages, params (int Position, int Seconds)[] cells)
        => new(
            number,
            cells.Select(c => new DiscSegment(["disc.iso"], c.Position * 1_000_000_000L, c.Seconds * 100_000L, TimeSpan.FromSeconds(c.Seconds))).ToList(),
            languages.Select((l, i) => new DiscStream(0x80 + i, "ac3", l) { IsAudio = true }).ToList(),
            []);
}
