using System.Collections.Generic;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Providers.Plugins.Audnexus.Api;

namespace MediaBrowser.Providers.Plugins.Audnexus;

/// <summary>
/// The link to the website of Audible.
/// </summary>
public class AudibleExternalUrlProvider : IExternalUrlProvider
{
    /// <inheritdoc />
    public string Name => "Audible";

    /// <inheritdoc />
    public IEnumerable<string> GetExternalUrls(BaseItem item)
    {
        if (item is AudioBook && item.TryGetProviderId(AudnexusPlugin.ProviderIdKey, out var asin))
        {
            yield return AudnexusClient.GetWebsite(asin, AudnexusClient.GetRegion(item.GetPreferredMetadataCountryCode(), item.GetPreferredMetadataLanguage()));
        }
    }
}
