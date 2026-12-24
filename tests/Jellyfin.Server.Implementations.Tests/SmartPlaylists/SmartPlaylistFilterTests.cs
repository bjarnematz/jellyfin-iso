using System;
using System.Collections.Generic;
using System.Linq;
using Emby.Server.Implementations.SmartPlaylists;
using MediaBrowser.Controller.Entities.Audio;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.SmartPlaylists;

public class SmartPlaylistFilterTests
{
    private static readonly DateTime _now = new(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Select_NotPlayedForDays_OldestFirst()
    {
        var rule = new SmartPlaylistRule { MinPlayCount = 1, NotPlayedForDays = 30, Sort = SmartPlaylistSort.LastPlayed };

        Assert.Equal(["B", "A"], Select(rule, Song("A", plays: 3, daysAgo: 50), Song("B", plays: 1, daysAgo: 90), Song("C", plays: 5, daysAgo: 2), Song("D")));
    }

    [Fact]
    public void Select_GenreAndYear_AllConditions()
    {
        var rule = new SmartPlaylistRule { Genres = ["rock"], ExcludeGenres = ["Live"], YearFrom = 1980, YearTo = 1989, Sort = SmartPlaylistSort.Name };

        Assert.Equal(["A"], Select(rule, Song("A", 1980, ["Rock"]), Song("B", 1990, ["Rock"]), Song("C", 1985, ["Pop"]), Song("D", 1985, ["Rock", "Live"]), Song("E", null, ["Rock"])));
    }

    [Fact]
    public void Select_LimitPerArtist_Respected()
    {
        var rule = new SmartPlaylistRule { MaxPerArtist = 2, Limit = 3 };
        var songs = Enumerable.Range(0, 10).Select(i => Song("A" + i, artist: "A")).Append(Song("B", artist: "B")).ToArray();

        var names = Select(rule, songs);

        Assert.Equal(3, names.Count);
        Assert.Contains("B", names);
    }

    [Fact]
    public void Select_Period_OnlyPlaybacksWithinPeriodCount()
    {
        var old = Song("Old", plays: 50);
        var current = Song("Current", plays: 3);
        var rule = new SmartPlaylistRule { MinPlayCount = 2, PlayCountDays = 60, Sort = SmartPlaylistSort.PlayCount };

        var result = SmartPlaylistFilter.Select(rule, [old, current], new Dictionary<Guid, int> { [current.Audio.Id] = 3 }, _now, new Random(1));

        Assert.Equal("Current", Assert.Single(result).Name);
    }

    private static List<string> Select(SmartPlaylistRule rule, params SmartPlaylistSong[] songs)
        => SmartPlaylistFilter.Select(rule, songs, null, _now, new Random(1)).Select(i => i.Name).ToList();

    private static SmartPlaylistSong Song(string name, int? year = null, string[]? genres = null, string artist = "Artist", int plays = 0, int? daysAgo = null)
        => new(
            new Audio { Id = Guid.NewGuid(), Name = name, ProductionYear = year, Genres = genres ?? [], Artists = [artist], AlbumArtists = [artist] },
            false,
            plays,
            daysAgo.HasValue ? _now.AddDays(-daysAgo.Value) : null);
}
