using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using MediaBrowser.Providers.Matching;
using MediaBrowser.Providers.Plugins.AcoustId.Api;

namespace MediaBrowser.Providers.Plugins.AcoustId;

/// <summary>
/// Finds the MusicBrainz id of a song by its sound. The other data is provided by MusicBrainz.
/// </summary>
public class AcoustIdProvider : IRemoteMetadataProvider<Audio, SongInfo>, IHasOrder
{
    private readonly AcoustIdClient _client;
    private readonly UncertainMatchStore _uncertainMatches;
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="AcoustIdProvider"/> class.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="uncertainMatches">The uncertain matches.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    public AcoustIdProvider(AcoustIdClient client, UncertainMatchStore uncertainMatches, IHttpClientFactory httpClientFactory)
    {
        _client = client;
        _uncertainMatches = uncertainMatches;
        _httpClientFactory = httpClientFactory;
    }

    /// <inheritdoc />
    public string Name => "AcoustID";

    /// <inheritdoc />
    /// MusicBrainz needs the id.
    public int Order => -1;

    /// <inheritdoc />
    public async Task<MetadataResult<Audio>> GetMetadata(SongInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);

        var result = new MetadataResult<Audio>();
        if (string.IsNullOrEmpty(AcoustIdPlugin.Instance?.Configuration.ApiKey)
            || !info.IsIdentifiedByPath
            || info.RunTimeTicks is null or <= 0
            || string.IsNullOrEmpty(info.Path))
        {
            return result;
        }

        if (info.TryGetProviderId(MetadataProvider.MusicBrainzRecording, out _))
        {
            _uncertainMatches.Set(info.Path, Name, []);
            return result;
        }

        var results = await _client.LookupAsync(info.Path, TimeSpan.FromTicks(info.RunTimeTicks.Value), cancellationToken).ConfigureAwait(false);
        var (match, candidates) = AcoustIdMatcher.FindMatch(info, results);
        _uncertainMatches.Set(info.Path, Name, candidates);
        if (match is not null)
        {
            result.Item = new Audio();
            result.Item.SetProviderId(MetadataProvider.MusicBrainzRecording, match.Id);
            result.HasMetadata = true;
        }

        return result;
    }

    /// <inheritdoc />
    public Task<IEnumerable<RemoteSearchResult>> GetSearchResults(SongInfo searchInfo, CancellationToken cancellationToken)
        => Task.FromResult<IEnumerable<RemoteSearchResult>>([]);

    /// <inheritdoc />
    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        => _httpClientFactory.CreateClient(NamedClient.Default).GetAsync(url, cancellationToken);
}
