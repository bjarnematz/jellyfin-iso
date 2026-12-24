using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Lyrics;
using MediaBrowser.Model.Lyrics;
using MediaBrowser.Model.Providers;
using MediaBrowser.Providers.Matching;

namespace MediaBrowser.Providers.Plugins.LrcLib;

/// <summary>
/// Gets lyrics from LRCLIB, which are synchronized for most songs.
/// </summary>
public class LrcLibProvider : ILyricProvider
{
    private const double MinSimilarity = 0.8;

    private static readonly TimeSpan _durationTolerance = TimeSpan.FromSeconds(3);

    private readonly LrcLibClient _client;

    /// <summary>
    /// Initializes a new instance of the <see cref="LrcLibProvider"/> class.
    /// </summary>
    /// <param name="client">The client.</param>
    public LrcLibProvider(LrcLibClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public string Name => "LRCLIB";

    /// <inheritdoc />
    public async Task<IEnumerable<RemoteLyricInfo>> SearchAsync(LyricSearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var artist = (request.ArtistNames ?? []).Concat(request.AlbumArtistsNames ?? []).FirstOrDefault(i => !string.IsNullOrWhiteSpace(i));
        if (string.IsNullOrWhiteSpace(request.SongName) || artist is null)
        {
            return [];
        }

        var title = TitleMatcher.RemoveAdditions(request.SongName);
        var songs = await _client.SearchAsync(title, artist, cancellationToken).ConfigureAwait(false);
        return songs
            .Where(i => !string.IsNullOrEmpty(i.SyncedLyrics) || !string.IsNullOrEmpty(i.PlainLyrics))
            .Where(i => IsMatch(i, title, artist, request))
            .OrderByDescending(i => !string.IsNullOrEmpty(i.SyncedLyrics))
            .ThenByDescending(i => TitleMatcher.GetSimilarity(i.TrackName, request.SongName))
            .ThenByDescending(i => TitleMatcher.GetSimilarity(i.AlbumName, request.AlbumName))
            .Select(i => new RemoteLyricInfo
            {
                Id = i.Id.ToString(CultureInfo.InvariantCulture),
                ProviderName = Name,
                Metadata = new LyricMetadata
                {
                    Title = i.TrackName,
                    Artist = i.ArtistName,
                    Album = i.AlbumName,
                    Length = i.Duration.HasValue ? TimeSpan.FromSeconds(i.Duration.Value).Ticks : null,
                    IsSynced = !string.IsNullOrEmpty(i.SyncedLyrics)
                },
                Lyrics = CreateResponse(i)
            });
    }

    /// <inheritdoc />
    public async Task<LyricResponse?> GetLyricsAsync(string id, CancellationToken cancellationToken)
    {
        var song = long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? await _client.GetAsync(number, cancellationToken).ConfigureAwait(false)
            : null;
        return song is null || (string.IsNullOrEmpty(song.SyncedLyrics) && string.IsNullOrEmpty(song.PlainLyrics)) ? null : CreateResponse(song);
    }

    private static bool IsMatch(LrcLibSong song, string title, string artist, LyricSearchRequest request)
    {
        // The user can choose from all results in the editor, but an automatic download has to be correct
        if (!request.IsAutomated)
        {
            return true;
        }

        return TitleMatcher.GetSimilarity(TitleMatcher.RemoveAdditions(song.TrackName ?? string.Empty), title) >= MinSimilarity
            && TitleMatcher.GetSimilarity(song.ArtistName, artist) >= MinSimilarity
            && TitleMatcher.IsSameDuration(request.Duration, song.Duration.HasValue ? TimeSpan.FromSeconds(song.Duration.Value).Ticks : null, _durationTolerance) is true;
    }

    private static LyricResponse CreateResponse(LrcLibSong song)
    {
        var isSynced = !string.IsNullOrEmpty(song.SyncedLyrics);
        return new LyricResponse
        {
            Format = isSynced ? "lrc" : "txt",
            Stream = new MemoryStream(Encoding.UTF8.GetBytes(isSynced ? song.SyncedLyrics! : song.PlainLyrics!))
        };
    }
}
