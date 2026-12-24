using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.Entities.Audio;

namespace Emby.Server.Implementations.SmartPlaylists;

/// <summary>
/// Chooses the songs for a rule.
/// </summary>
public static class SmartPlaylistFilter
{
    /// <summary>
    /// Chooses the songs.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="songs">All songs.</param>
    /// <param name="playCounts">The number of playbacks within the period of the rule, or <c>null</c> if all playbacks count.</param>
    /// <param name="now">The current time.</param>
    /// <param name="random">The random number generator.</param>
    /// <returns>The songs in the order of the playlist.</returns>
    public static IReadOnlyList<Audio> Select(SmartPlaylistRule rule, IEnumerable<SmartPlaylistSong> songs, IReadOnlyDictionary<Guid, int>? playCounts, DateTime now, Random random)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(songs);
        ArgumentNullException.ThrowIfNull(random);

        if (playCounts is not null)
        {
            songs = songs.Select(i => i with { PlayCount = playCounts.GetValueOrDefault(i.Audio.Id) });
        }

        var matches = songs.Where(i => IsMatch(rule, i, now)).ToArray();

        // Songs with the same value are not always in the same order
        random.Shuffle(matches);
        IEnumerable<Audio> sorted = Sort(rule.Sort, matches).Select(i => i.Audio);
        if (rule.MaxPerArtist is > 0)
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            sorted = sorted.Where(i =>
            {
                var artist = GetArtist(i);
                var count = counts.GetValueOrDefault(artist);
                counts[artist] = count + 1;
                return count < rule.MaxPerArtist;
            });
        }

        return sorted.Take(Math.Max(1, rule.Limit)).ToList();
    }

    private static bool IsMatch(SmartPlaylistRule rule, SmartPlaylistSong song, DateTime now)
    {
        var audio = song.Audio;
        var minutes = audio.RunTimeTicks / (double)TimeSpan.TicksPerMinute;
        return ContainsAny(audio.Genres, rule.Genres, true)
            && (rule.ExcludeGenres.Count == 0 || !ContainsAny(audio.Genres, rule.ExcludeGenres, false))
            && ContainsAny(audio.Artists.Concat(audio.AlbumArtists), rule.Artists, true)
            && ContainsAny(audio.Tags, rule.Tags, true)
            && (string.IsNullOrEmpty(rule.PathContains) || audio.Path?.Contains(rule.PathContains, StringComparison.OrdinalIgnoreCase) == true)
            && (rule.YearFrom is null || audio.ProductionYear >= rule.YearFrom)
            && (rule.YearTo is null || audio.ProductionYear <= rule.YearTo)
            && (rule.IsFavorite is null || song.IsFavorite == rule.IsFavorite)
            && (rule.MinPlayCount is null || song.PlayCount >= rule.MinPlayCount)
            && (rule.MaxPlayCount is null || song.PlayCount <= rule.MaxPlayCount)
            && (rule.NotPlayedForDays is null || song.LastPlayed is null || song.LastPlayed < now.AddDays(-rule.NotPlayedForDays.Value))
            && (rule.AddedWithinDays is null || audio.DateCreated >= now.AddDays(-rule.AddedWithinDays.Value))
            && (rule.MinMinutes is null || minutes >= rule.MinMinutes)
            && (rule.MaxMinutes is null || minutes <= rule.MaxMinutes);
    }

    private static bool ContainsAny(IEnumerable<string> values, IReadOnlyList<string> allowed, bool resultIfEmpty)
        => allowed.Count == 0 ? resultIfEmpty : values.Any(i => allowed.Contains(i, StringComparer.OrdinalIgnoreCase));

    private static IEnumerable<SmartPlaylistSong> Sort(SmartPlaylistSort sort, IEnumerable<SmartPlaylistSong> songs)
        => sort switch
        {
            SmartPlaylistSort.Artist => songs
                .OrderBy(i => GetArtist(i.Audio), StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(i => i.Audio.ProductionYear)
                .ThenBy(i => i.Audio.Album, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(i => i.Audio.ParentIndexNumber)
                .ThenBy(i => i.Audio.IndexNumber),
            SmartPlaylistSort.Name => songs.OrderBy(i => i.Audio.Name, StringComparer.CurrentCultureIgnoreCase),
            SmartPlaylistSort.Year => songs.OrderBy(i => i.Audio.ProductionYear ?? int.MaxValue),
            SmartPlaylistSort.Added => songs.OrderByDescending(i => i.Audio.DateCreated),
            SmartPlaylistSort.LastPlayed => songs.OrderBy(i => i.LastPlayed ?? DateTime.MinValue),
            SmartPlaylistSort.PlayCount => songs.OrderByDescending(i => i.PlayCount).ThenByDescending(i => i.LastPlayed),
            _ => songs
        };

    private static string GetArtist(Audio audio)
        => audio.AlbumArtists.Count > 0 ? audio.AlbumArtists[0] : audio.Artists.Count > 0 ? audio.Artists[0] : string.Empty;
}
