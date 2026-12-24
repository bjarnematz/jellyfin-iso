using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using MediaBrowser.Providers.Plugins.Audnexus.Api;

namespace MediaBrowser.Providers.Plugins.Audnexus;

/// <summary>
/// Gets the cover of an audiobook.
/// </summary>
public class AudnexusImageProvider : IRemoteImageProvider
{
    private readonly AudnexusClient _client;
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudnexusImageProvider"/> class.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    public AudnexusImageProvider(AudnexusClient client, IHttpClientFactory httpClientFactory)
    {
        _client = client;
        _httpClientFactory = httpClientFactory;
    }

    /// <inheritdoc />
    public string Name => AudnexusPlugin.ProviderName;

    /// <inheritdoc />
    public bool Supports(BaseItem item)
        => item is AudioBook;

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedImages(BaseItem item)
        => [ImageType.Primary];

    /// <inheritdoc />
    public async Task<IEnumerable<RemoteImageInfo>> GetImages(BaseItem item, CancellationToken cancellationToken)
    {
        if (!item.TryGetProviderId(AudnexusPlugin.ProviderIdKey, out var asin))
        {
            return [];
        }

        var region = AudnexusClient.GetRegion(item.GetPreferredMetadataCountryCode(), item.GetPreferredMetadataLanguage());
        var book = await _client.GetBookAsync(asin, region, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrEmpty(book?.Image) ? [] : [new RemoteImageInfo { ProviderName = Name, Url = book.Image, Type = ImageType.Primary }];
    }

    /// <inheritdoc />
    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        => _httpClientFactory.CreateClient(NamedClient.Default).GetAsync(url, cancellationToken);
}
