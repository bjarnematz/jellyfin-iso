using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Providers.Matching;

namespace MediaBrowser.Providers.Plugins.Audnexus.Api;

/// <summary>
/// Searches the Audible catalog and gets the details from Audnexus.
/// </summary>
public sealed class AudnexusClient : IDisposable
{
    private static readonly Dictionary<string, string> _domains = new(StringComparer.OrdinalIgnoreCase)
    {
        ["us"] = "com",
        ["ca"] = "ca",
        ["uk"] = "co.uk",
        ["au"] = "com.au",
        ["fr"] = "fr",
        ["de"] = "de",
        ["jp"] = "co.jp",
        ["it"] = "it",
        ["in"] = "in",
        ["es"] = "es"
    };

    private readonly RateLimitedClient _client;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudnexusClient"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    public AudnexusClient(IHttpClientFactory httpClientFactory)
    {
        // Audnexus allows 100 requests per minute
        _client = new RateLimitedClient(httpClientFactory, TimeSpan.FromMilliseconds(600));
    }

    /// <summary>
    /// Gets the Audible store for a library.
    /// </summary>
    /// <param name="country">The country of the library.</param>
    /// <param name="language">The language of the library.</param>
    /// <returns>The store.</returns>
    public static string GetRegion(string? country, string? language)
    {
        var configured = AudnexusPlugin.Instance?.Configuration.Region;
        if (!string.IsNullOrEmpty(configured) && _domains.ContainsKey(configured))
        {
            return configured;
        }

        // Audiobooks are more often in the language of the user than in that of the country
        if (!string.IsNullOrEmpty(language) && language.StartsWith("de", StringComparison.OrdinalIgnoreCase))
        {
            return "de";
        }

        return country?.ToLowerInvariant() switch
        {
            "gb" or "ie" => "uk",
            "at" or "ch" => "de",
            "nz" => "au",
            { } other when _domains.ContainsKey(other) => other,
            _ => "us"
        };
    }

    /// <summary>
    /// Gets the website of an audiobook.
    /// </summary>
    /// <param name="asin">The Audible id.</param>
    /// <param name="region">The store.</param>
    /// <returns>The address.</returns>
    public static string GetWebsite(string asin, string region)
        => $"https://www.audible.{_domains[region]}/pd/{Uri.EscapeDataString(asin)}";

    /// <summary>
    /// Searches for audiobooks.
    /// </summary>
    /// <param name="title">The title, or any words if there is no author.</param>
    /// <param name="author">The author.</param>
    /// <param name="region">The store.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The audiobooks, best result first.</returns>
    public async Task<IReadOnlyList<AudibleProduct>> SearchAsync(string title, string? author, string region, CancellationToken cancellationToken)
    {
        var server = AudnexusPlugin.Instance?.Configuration.AudibleServer;
        if (string.IsNullOrEmpty(server))
        {
            server = "https://api.audible." + _domains[region];
        }

        var query = string.IsNullOrEmpty(author)
            ? "keywords=" + Uri.EscapeDataString(title)
            : $"title={Uri.EscapeDataString(title)}&author={Uri.EscapeDataString(author)}";
        var url = $"{server}/1.0/catalog/products?num_results=20&products_sort_by=Relevance&response_groups=contributors,media,product_attrs,product_desc,series&{query}";
        var result = await _client.GetAsync<AudibleSearchResult>(url, cancellationToken).ConfigureAwait(false);
        return result?.Products?.Where(i => !string.IsNullOrEmpty(i.Asin) && !string.IsNullOrEmpty(i.Title)).ToList() ?? [];
    }

    /// <summary>
    /// Gets an audiobook.
    /// </summary>
    /// <param name="asin">The Audible id.</param>
    /// <param name="region">The store.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The audiobook, or <c>null</c> if it isn't known.</returns>
    public Task<AudnexusBook?> GetBookAsync(string asin, string region, CancellationToken cancellationToken)
    {
        var server = AudnexusPlugin.Instance?.Configuration.AudnexusServer ?? "https://api.audnex.us";
        return _client.GetAsync<AudnexusBook>($"{server}/books/{Uri.EscapeDataString(asin.ToUpperInvariant())}?region={region}", cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
        => _client.Dispose();
}
