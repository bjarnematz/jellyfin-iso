using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;

namespace MediaBrowser.Providers.Matching;

/// <summary>
/// Requests JSON data from an online service without exceeding the allowed number of requests.
/// </summary>
public sealed class RateLimitedClient : IDisposable
{
    private const int MaxAttempts = 3;

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly TimeSpan _interval;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private DateTime _nextRequest = DateTime.MinValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="RateLimitedClient"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="interval">The minimum time between two requests.</param>
    public RateLimitedClient(IHttpClientFactory httpClientFactory, TimeSpan interval)
    {
        _httpClientFactory = httpClientFactory;
        _interval = interval;
    }

    /// <summary>
    /// Requests data.
    /// </summary>
    /// <param name="createRequest">Creates the request, which is sent again if the service is busy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <returns>The data, or <c>null</c> if the service doesn't know the requested object.</returns>
    public async Task<T?> SendAsync<T>(Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
        where T : class
    {
        for (var attempt = 1; ; attempt++)
        {
            await WaitAsync(cancellationToken).ConfigureAwait(false);

            using var request = createRequest();
            using var response = await _httpClientFactory.CreateClient(NamedClient.Default).SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable && attempt < MaxAttempts)
            {
                var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * attempt);
                await Task.Delay(delay < TimeSpan.FromMinutes(1) ? delay : TimeSpan.FromMinutes(1), cancellationToken).ConfigureAwait(false);
                continue;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(_jsonOptions, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Requests data.
    /// </summary>
    /// <param name="url">The address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <typeparam name="T">The type of the data.</typeparam>
    /// <returns>The data, or <c>null</c> if the service doesn't know the requested object.</returns>
    public Task<T?> GetAsync<T>(string url, CancellationToken cancellationToken)
        where T : class
        => SendAsync<T>(() => new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);

    /// <inheritdoc />
    public void Dispose()
        => _lock.Dispose();

    private async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var delay = _nextRequest - DateTime.UtcNow;
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }

            _nextRequest = DateTime.UtcNow + _interval;
        }
        finally
        {
            _lock.Release();
        }
    }
}
