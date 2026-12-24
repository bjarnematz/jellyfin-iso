using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Emby.Naming.Audio;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using MediaBrowser.Providers.Matching;
using MetaBrainz.MusicBrainz;
using MetaBrainz.MusicBrainz.Interfaces.Entities;
using Microsoft.Extensions.Logging;

namespace MediaBrowser.Providers.Plugins.MusicBrainz;

/// <summary>
/// Gets the names, the year and the genres of a song from MusicBrainz.
/// </summary>
public class MusicBrainzTrackProvider : IRemoteMetadataProvider<Audio, SongInfo>, IHasOrder
{
    private const int MaxGenres = 3;

    private readonly UncertainMatchStore _uncertainMatches;
    private readonly ILogger<MusicBrainzTrackProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MusicBrainzTrackProvider"/> class.
    /// </summary>
    /// <param name="uncertainMatches">The uncertain matches.</param>
    /// <param name="logger">The logger.</param>
    public MusicBrainzTrackProvider(UncertainMatchStore uncertainMatches, ILogger<MusicBrainzTrackProvider> logger)
    {
        _uncertainMatches = uncertainMatches;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "MusicBrainz";

    /// <inheritdoc />
    public int Order => 0;

    /// <inheritdoc />
    public async Task<MetadataResult<Audio>> GetMetadata(SongInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);

        var result = new MetadataResult<Audio>();
        var query = Plugin.Instance!.MusicBrainzQuery;
        var id = MusicBrainzQueryExtensions.ParseMusicBrainzId(info.GetProviderId(MetadataProvider.MusicBrainzRecording), "recording", _logger);
        if (id.HasValue)
        {
            _uncertainMatches.Set(info.Path, Name, []);
        }
        else if (!MusicPathParser.IsPlaceholder(info.Name))
        {
            var results = await query.FindRecordingsWithRetryAsync(MusicBrainzRecordingMatcher.CreateQuery(info), _logger, cancellationToken).ConfigureAwait(false);
            var (match, candidates) = MusicBrainzRecordingMatcher.FindMatch(info, results.Results.Select(i => i.Item));

            // Songs with complete tags don't have to be checked by the user
            _uncertainMatches.Set(info.Path, Name, info.IsIdentifiedByPath ? candidates : []);
            id = match?.Id;
        }

        if (!id.HasValue)
        {
            return result;
        }

        var recording = await query.LookupRecordingOrNullAsync(
            id.Value,
            Include.ArtistCredits | Include.Releases | Include.ReleaseGroups | Include.Media | Include.Genres,
            _logger,
            cancellationToken).ConfigureAwait(false);
        if (recording is not null)
        {
            result.Item = new Audio();
            Populate(result, info, recording);
            result.HasMetadata = true;
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(SongInfo searchInfo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(searchInfo);

        if (string.IsNullOrWhiteSpace(searchInfo.Name))
        {
            return [];
        }

        var results = await Plugin.Instance!.MusicBrainzQuery.FindRecordingsWithRetryAsync(MusicBrainzRecordingMatcher.CreateQuery(searchInfo), _logger, cancellationToken).ConfigureAwait(false);
        return results.Results.Select(i =>
        {
            var result = new RemoteSearchResult
            {
                Name = i.Item.Title,
                ProductionYear = i.Item.FirstReleaseDate?.Year,
                AlbumArtist = new RemoteSearchResult { Name = i.Item.ArtistCredit?.FirstOrDefault()?.Name },
                SearchProviderName = Name
            };
            result.SetProviderId(MetadataProvider.MusicBrainzRecording, i.Item.Id.ToString());
            return result;
        });
    }

    /// <inheritdoc />
    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <summary>
    /// Fills in the data. Tags in the file are never replaced.
    /// </summary>
    internal static void Populate(MetadataResult<Audio> result, SongInfo info, IRecording recording)
    {
        var item = result.Item;
        item.SetProviderId(MetadataProvider.MusicBrainzRecording, recording.Id.ToString());

        var credits = recording.ArtistCredit ?? [];
        var artists = credits.Select(i => i.Artist?.Name ?? i.Name).OfType<string>().Where(i => i.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (info.IsIdentifiedByPath || string.IsNullOrEmpty(info.Name))
        {
            item.Name = recording.Title;
        }

        // If the artist is missing, MusicBrainz also has to decide about the album
        var release = MusicBrainzRecordingMatcher.FindRelease(info.Album, recording.Releases);
        if (string.IsNullOrEmpty(info.Album))
        {
            item.Album = release?.Title;
        }

        if (artists.Length > 0 && (info.IsIdentifiedByPath || info.Artists.Count == 0))
        {
            var albumArtists = info.AlbumArtists.Count > 0 && !string.IsNullOrEmpty(info.Album) ? info.AlbumArtists : artists.Take(1).ToArray();
            item.Artists = artists;
            item.AlbumArtists = albumArtists;
            foreach (var artist in albumArtists)
            {
                result.AddPerson(new PersonInfo { Name = artist, Type = PersonKind.AlbumArtist });
            }

            foreach (var artist in artists)
            {
                result.AddPerson(new PersonInfo { Name = artist, Type = PersonKind.Artist });
            }
        }

        if (credits.Count > 0 && credits[0].Artist is { } mainArtist)
        {
            item.SetProviderId(MetadataProvider.MusicBrainzArtist, mainArtist.Id.ToString());
        }

        var date = recording.FirstReleaseDate ?? release?.ReleaseGroup?.FirstReleaseDate;
        if (info.Year is null && date?.Year is not null)
        {
            item.ProductionYear = date.Year;
            item.PremiereDate = date.NearestDate;
        }

        if (release is not null)
        {
            // The number is wrong if the song comes from another edition, so it is only used if there is none
            var medium = release.Media?.FirstOrDefault(i => i.Tracks?.Count > 0);
            if (info.IndexNumber is null && !string.IsNullOrEmpty(info.Album) && medium?.Tracks![0].Position is { } position)
            {
                item.IndexNumber = position;
                item.ParentIndexNumber = info.ParentIndexNumber ?? (release.Media!.Count > 1 || medium.Position > 1 ? medium.Position : null);
            }

            if (release.ReleaseGroup is not null)
            {
                item.SetProviderId(MetadataProvider.MusicBrainzReleaseGroup, release.ReleaseGroup.Id.ToString());
            }
        }

        // Genres are added by users, and many recordings don't have any
        release ??= MusicBrainzRecordingMatcher.FindRelease(null, recording.Releases);
        var genres = new[] { recording.Genres, release?.ReleaseGroup?.Genres, release?.Genres, credits.Count > 0 ? credits[0].Artist?.Genres : null }
            .FirstOrDefault(i => i?.Count > 0) ?? [];
        item.Genres = genres
            .OrderByDescending(i => i.VoteCount)
            .Select(i => i.Name)
            .OfType<string>()
            .Take(MaxGenres)
            .Select(i => char.ToUpperInvariant(i[0]) + i[1..])
            .ToArray();
    }
}
