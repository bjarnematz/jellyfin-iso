using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace MediaBrowser.Providers.Plugins.Audnexus;

/// <summary>
/// The Audible id (ASIN) of an audiobook.
/// </summary>
public class AudibleExternalId : IExternalId
{
    /// <inheritdoc />
    public string ProviderName => "Audible";

    /// <inheritdoc />
    public string Key => AudnexusPlugin.ProviderIdKey;

    /// <inheritdoc />
    public ExternalIdMediaType? Type => null;

    /// <inheritdoc />
    public bool Supports(IHasProviderIds item)
        => item is AudioBook;
}
