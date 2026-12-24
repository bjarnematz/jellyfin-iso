using MediaBrowser.Model.Plugins;

namespace MediaBrowser.Providers.Plugins.AcoustId.Configuration;

/// <summary>
/// The configuration of the AcoustID plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the API key of the application. Without it, songs are only identified by their names.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address of the server.
    /// </summary>
    public string Server { get; set; } = "https://api.acoustid.org";
}
