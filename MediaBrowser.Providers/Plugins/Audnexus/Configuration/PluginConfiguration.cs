using MediaBrowser.Model.Plugins;

namespace MediaBrowser.Providers.Plugins.Audnexus.Configuration;

/// <summary>
/// The configuration of the Audnexus plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the Audible store, such as "de" or "us". If empty, it depends on the country of the library.
    /// </summary>
    public string Region { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address of the Audnexus server.
    /// </summary>
    public string AudnexusServer { get; set; } = "https://api.audnex.us";

    /// <summary>
    /// Gets or sets the address of the Audible catalog. If empty, it depends on the store.
    /// </summary>
    public string AudibleServer { get; set; } = string.Empty;
}
