using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.MediaEncoding.Discs;
using Xunit;

namespace Jellyfin.MediaEncoding.Tests.Discs;

public class DiscExtraFinderTests
{
    [Fact]
    public void SelectExtras_MenusAndNotices_ReturnsOnlyBonusFeatures()
    {
        // Structure of real discs
        var main = Create(1, 5, ("18", 7448));
        DiscTitle[] titles =
        [
            Create(0, 1, ("0", 12)),
            main,
            Create(3, 1, Enumerable.Repeat(("1", 141), 100).Prepend(("2", 52)).ToArray()),
            Create(4, 1, ("1", 141)),
            Create(5, 1, ("2", 52)),
            Create(67, 0, ("13", 341)),
            Create(70, 1, ("112", 120)) with { HasEndlessStill = true },
            Create(126, 1, ("104", 1282)),
            Create(127, 1, ("105", 52)),
            Create(134, 3, ("18", 7448))
        ];

        Assert.Equal([126, 127], Select(titles, main));
    }

    [Fact]
    public void SelectExtras_PlayAllAndRepeatedTitles_ReturnsEachFeatureOnce()
    {
        var main = Create(1, 2, ("1", 6000));
        DiscTitle[] titles =
        [
            main,
            Create(2, 1, ("2", 160), ("3", 230), ("4", 210)),
            Create(3, 1, ("2", 160)),
            Create(4, 1, ("3", 230)),
            Create(5, 1, ("4", 210)),
            Create(6, 2, ("4", 210))
        ];

        Assert.Equal([3, 4, 6], Select(titles, main));
    }

    [Fact]
    public void SelectExtras_OtherVersionOfFeature_IsNoExtra()
    {
        var main = Create(1, 2, ("1", 3000), ("2", 200), ("3", 3000));
        var theatrical = Create(2, 2, ("1", 3000), ("3", 3000));
        var storyboard = Create(3, 2, ("4", 6200));

        Assert.Equal([3], Select([main, theatrical, storyboard], main));
    }

    [Fact]
    public void SelectExtras_NoticesOfDvd_AreNoExtras()
    {
        // Lengths of real discs
        var main = Create(1, 2, ("1", 6000));
        DiscStream[] unknownLanguage = [new DiscStream(0x80, null, null) { IsAudio = true }];
        DiscTitle[] titles =
        [
            main,
            Create(4, 1, ("4", 43)),
            Create(6, 1, ("6", 54)),
            Create(20, 1, ("20", 57)) with { Streams = unknownLanguage },
            Create(21, 1, ("21", 46)) with { Streams = unknownLanguage },
            Create(22, 1, ("22", 106)) with { Streams = unknownLanguage }
        ];

        Assert.Equal([4, 6, 22], Select(titles, main, true));
    }

    [Fact]
    public void SelectExtras_SameVideoStoredTwice_ReturnsItOnce()
    {
        // Structure of a real disc
        var main = Create(1, 2, ("1", 6000));
        var trailer = CreateTrailer(5, 0, (105.64, 70447104), (0.48, 24576));
        var copy = CreateTrailer(7, 70500352, (105.64, 70447104), (0.48, 24576));
        var shortCopy = CreateTrailer(8, 70500352, (105.64, 70447104));
        var other = CreateTrailer(9, 150000000, (106, 68000000));

        Assert.Equal([5, 9], Select([main, trailer, copy, shortCopy, other], main, true));

        static DiscTitle CreateTrailer(int number, long start, params (double Seconds, long Size)[] cells)
        {
            var segments = new List<DiscSegment>();
            foreach (var (seconds, size) in cells)
            {
                segments.Add(new DiscSegment(["VTS_02_1.VOB"], start, size, TimeSpan.FromSeconds(seconds)));
                start += size;
            }

            return new DiscTitle(number, segments, [new DiscStream(0x80, null, "deu") { IsAudio = true }], []);
        }
    }

    [Theory]
    [InlineData(7480, 7482, 1)] // Movie with a storyboard version
    [InlineData(5180, 5184, 1)]
    [InlineData(5180, 5300, 2)] // Series with long episodes
    [InlineData(1500, 1500, 2)]
    public void GetEpisodes_TwoSimilarTitles_RecognizesVersionsOfMovie(int first, int second, int expected)
    {
        var main = Create(1, 1, ("1", first));

        Assert.Equal(expected, DiscInspector.GetEpisodes([main, Create(2, 1, ("2", second))], main).Count);
    }

    [Fact]
    public void SelectExtras_NoMainTitle_ReturnsNothing()
        => Assert.Empty(DiscExtraFinder.SelectExtras([Create(1, 1, ("1", 100))], null, false));

    private static IEnumerable<int> Select(IReadOnlyList<DiscTitle> titles, DiscTitle main, bool isDvd = false)
        => DiscExtraFinder.SelectExtras(titles, main, isDvd).Select(e => e.TitleNumber);

    private static DiscTitle Create(int number, int audioTracks, params (string Clip, int Seconds)[] clips)
        => new(
            number,
            clips.Select(c => new DiscSegment([c.Clip], 0, c.Seconds * 1000, TimeSpan.FromSeconds(c.Seconds)) { IsWholeFile = true }).ToList(),
            Enumerable.Range(0x1100, audioTracks).Select(id => new DiscStream(id, null, "deu") { IsAudio = true }).ToList(),
            []);
}
