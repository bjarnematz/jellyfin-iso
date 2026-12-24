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

    /// <summary>
    /// Gets or sets the ISO 639-2 code of the language in which every movie and episode should be available.
    /// </summary>
    public string AudioLanguage { get; set; } = "deu";

    /// <summary>
    /// Gets or sets the path to the folder into which new discs are uploaded.
    /// </summary>
    public string InboxFolder { get; set; } = string.Empty;
}
