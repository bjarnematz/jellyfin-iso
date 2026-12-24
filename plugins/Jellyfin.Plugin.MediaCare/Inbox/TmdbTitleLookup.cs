using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Providers.Plugins.Tmdb;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// Searches at TMDb.
/// </summary>
public class TmdbTitleLookup : ITitleLookup
{
    // The run time needs a request for each movie
    private const int MaxResults = 6;

    private readonly TmdbClientManager _client;
    private readonly IServerConfigurationManager _configurationManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="TmdbTitleLookup"/> class.
    /// </summary>
    /// <param name="client">The TMDb client of the server.</param>
    /// <param name="configurationManager">The configuration manager.</param>
    public TmdbTitleLookup(TmdbClientManager client, IServerConfigurationManager configurationManager)
    {
        _client = client;
        _configurationManager = configurationManager;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TitleCandidate>> SearchAsync(string name, int? year, bool isSeries, CancellationToken cancellationToken)
    {
        var language = _configurationManager.Configuration.PreferredMetadataLanguage;
        var country = _configurationManager.Configuration.MetadataCountryCode;
        if (isSeries)
        {
            var series = await _client.SearchSeriesAsync(name, language, country, year ?? 0, cancellationToken).ConfigureAwait(false) ?? [];
            return series
                .Take(MaxResults)
                .Select(s => new TitleCandidate(s.Id, s.Name ?? s.OriginalName ?? name, s.OriginalName, s.FirstAirDate?.Year, null, _client.GetPosterUrl(s.PosterPath)))
                .ToList();
        }

        var movies = await _client.SearchMovieAsync(name, year ?? 0, language, country, cancellationToken).ConfigureAwait(false) ?? [];
        return await Task.WhenAll(movies.Take(MaxResults).Select(async m =>
        {
            var details = await _client.GetMovieAsync(m.Id, language, null, country, cancellationToken).ConfigureAwait(false);
            return new TitleCandidate(
                m.Id,
                m.Title ?? m.OriginalTitle ?? name,
                m.OriginalTitle,
                m.ReleaseDate?.Year,
                details?.Runtime > 0 ? TimeSpan.FromMinutes(details.Runtime.Value) : null,
                _client.GetPosterUrl(m.PosterPath));
        })).ConfigureAwait(false);
    }
}
