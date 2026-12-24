using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Providers.Matching;
using MetaBrainz.MusicBrainz.Interfaces.Entities;

namespace MediaBrowser.Providers.Plugins.MusicBrainz;

/// <summary>
/// Decides whether a recording from MusicBrainz is the song of the user.
/// </summary>
public static class MusicBrainzRecordingMatcher
{
    private const double MinCertainTitle = 0.9;
    private const double MinPossibleTitle = 0.6;
    private const double MinArtist = 0.85;
    private const double MinAlbum = 0.75;

    private static readonly TimeSpan _durationTolerance = TimeSpan.FromSeconds(7);

    /// <summary>
    /// Finds the best recording.
    /// </summary>
    /// <param name="info">The data from the file and its name.</param>
    /// <param name="recordings">The search results.</param>
    /// <returns>The certain match, and the possible matches if there is no certain one.</returns>
    public static (IRecording? Match, IReadOnlyList<MatchCandidate> Candidates) FindMatch(SongInfo info, IEnumerable<IRecording> recordings)
    {
        var rated = recordings
            .Where(i => !string.IsNullOrEmpty(i.Title) && !i.Video)
            .Select(i => (Recording: i, Rating: Rate(info, i)))
            .Where(i => i.Rating.Score >= MinPossibleTitle)
            .OrderByDescending(i => i.Rating.IsCertain)
            .ThenByDescending(i => i.Rating.Score)
            .ToList();
        if (rated.Count > 0 && rated[0].Rating.IsCertain)
        {
            return (rated[0].Recording, []);
        }

        return (null, rated.Take(5).Select(i => new MatchCandidate(i.Recording.Id.ToString(), GetDescription(i.Recording), Math.Round(i.Rating.Score, 2))).ToList());
    }

    /// <summary>
    /// Chooses the release from which the song most likely comes.
    /// </summary>
    /// <param name="album">The album from the tags or the folder.</param>
    /// <param name="releases">The releases with the song.</param>
    /// <returns>The release, or <c>null</c> if no one fits to the album.</returns>
    public static IRelease? FindRelease(string? album, IEnumerable<IRelease>? releases)
    {
        releases ??= [];
        if (!string.IsNullOrEmpty(album))
        {
            return releases
                .Select(i => (Release: i, Score: GetTitleSimilarity(album, i.Title)))
                .Where(i => i.Score >= MinAlbum)
                .OrderByDescending(i => i.Score)
                .ThenBy(i => i.Release.Date?.NearestDate ?? DateTime.MaxValue)
                .FirstOrDefault().Release;
        }

        // The original album instead of compilations, live albums and singles
        return releases
            .OrderByDescending(i => string.Equals(i.Status, "Official", StringComparison.OrdinalIgnoreCase))
            .ThenBy(i => i.ReleaseGroup?.SecondaryTypes?.Count ?? 0)
            .ThenByDescending(i => string.Equals(i.ReleaseGroup?.PrimaryType, "Album", StringComparison.OrdinalIgnoreCase))
            .ThenBy(i => i.Date?.NearestDate ?? DateTime.MaxValue)
            .FirstOrDefault();
    }

    /// <summary>
    /// Creates a search query.
    /// </summary>
    /// <param name="info">The data from the file and its name.</param>
    /// <returns>The query.</returns>
    public static string CreateQuery(SongInfo info)
    {
        var query = $"recording:({Escape(TitleMatcher.RemoveAdditions(info.Name))})";
        var artist = info.Artists.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i)) ?? info.AlbumArtists.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i));
        if (artist is not null)
        {
            query += $" AND artist:({Escape(artist)})";
        }

        return query + " AND video:false";
    }

    private static (double Score, bool IsCertain) Rate(SongInfo info, IRecording recording)
    {
        var title = GetTitleSimilarity(info.Name, recording.Title);
        var artists = info.Artists.Concat(info.AlbumArtists).Where(i => !string.IsNullOrWhiteSpace(i)).ToList();
        var artist = artists.Count == 0 ? 0 : artists.Max(i => GetArtistSimilarity(i, recording));
        var isSameDuration = TitleMatcher.IsSameDuration(info.RunTimeTicks, recording.Length?.Ticks, _durationTolerance);
        var isSameAlbum = !string.IsNullOrEmpty(info.Album) && FindRelease(info.Album, recording.Releases) is not null;

        // Without the artist, only a song with the same title and duration on the same album is certain
        var isCertain = title >= MinCertainTitle
            && (artist >= MinArtist ? isSameDuration is true || (isSameDuration is null && isSameAlbum) : artists.Count == 0 && isSameDuration is true && isSameAlbum);

        // There are usually several recordings with the same title: Album, live and remastered versions
        var score = (title * 0.5) + (artist * 0.3) + (isSameDuration is true ? 0.1 : 0) + (isSameAlbum ? 0.1 : 0) - (IsVersion(recording) ? 0.05 : 0);
        return (score, isCertain);
    }

    private static bool IsVersion(IRecording recording)
        => !string.IsNullOrEmpty(recording.Disambiguation);

    private static double GetTitleSimilarity(string? first, string? second)
        => string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second)
            ? 0
            : Math.Max(
                TitleMatcher.GetSimilarity(first, second),
                0.95 * TitleMatcher.GetSimilarity(TitleMatcher.RemoveAdditions(first), TitleMatcher.RemoveAdditions(second)));

    private static double GetArtistSimilarity(string artist, IRecording recording)
    {
        var credits = recording.ArtistCredit;
        if (credits is null || credits.Count == 0)
        {
            return 0;
        }

        var all = string.Concat(credits.Select(i => (i.Name ?? i.Artist?.Name) + i.JoinPhrase));
        return credits
            .SelectMany(i => new[] { i.Name, i.Artist?.Name })
            .Append(all)
            .Max(i => TitleMatcher.GetSimilarity(artist, i));
    }

    private static string GetDescription(IRecording recording)
    {
        var artist = string.Concat(recording.ArtistCredit?.Select(i => (i.Name ?? i.Artist?.Name) + i.JoinPhrase) ?? []);
        var album = FindRelease(null, recording.Releases)?.Title;
        return $"{artist} - {recording.Title} | {recording.Disambiguation} | {album} | {recording.Length:m\\:ss}";
    }

    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if ("+-&|!(){}[]^\"~*?:\\/".Contains(c, StringComparison.Ordinal))
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        // Operators are only recognized in upper case
        return builder.ToString().ToLowerInvariant();
    }
}
