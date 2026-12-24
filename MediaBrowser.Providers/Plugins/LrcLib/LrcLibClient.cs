using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Providers.Matching;
using Microsoft.Extensions.Configuration;

namespace MediaBrowser.Providers.Plugins.LrcLib;

/// <summary>
/// Gets lyrics from LRCLIB.
/// </summary>
public sealed class LrcLibClient : IDisposable
{
    private readonly RateLimitedClient _client;
    private readonly string _server;

    /// <summary>
    /// Initializes a new instance of the <see cref="LrcLibClient"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="configuration">The startup configuration, which can contain the address of another server.</param>
    public LrcLibClient(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _client = new RateLimitedClient(httpClientFactory, TimeSpan.FromMilliseconds(300));
        _server = configuration["LrcLib:Server"] ?? "https://lrclib.net";
    }

    /// <summary>
    /// Searches for a song.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="artist">The artist.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The songs.</returns>
    public async Task<IReadOnlyList<LrcLibSong>> SearchAsync(string title, string artist, CancellationToken cancellationToken)
        => await _client.GetAsync<List<LrcLibSong>>($"{_server}/api/search?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}", cancellationToken).ConfigureAwait(false) ?? [];

    /// <summary>
    /// Gets a song.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The song, or <c>null</c> if it doesn't exist anymore.</returns>
    public Task<LrcLibSong?> GetAsync(long id, CancellationToken cancellationToken)
        => _client.GetAsync<LrcLibSong>($"{_server}/api/get/{id.ToString(CultureInfo.InvariantCulture)}", cancellationToken);

    /// <inheritdoc />
    public void Dispose()
        => _client.Dispose();
}
