using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.MediaCare.Configuration;

/// <summary>
/// The settings of the plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether the search finds titles despite typing errors.
    /// </summary>
    public bool EnableFuzzySearch { get; set; } = true;
}
