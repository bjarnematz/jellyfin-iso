using System;
using System.Collections.Generic;
using Jellyfin.Plugin.MediaCare.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.MediaCare;

/// <summary>
/// The plugin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">The application paths.</param>
    /// <param name="xmlSerializer">The XML serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>
    /// Gets the running plugin.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Medienpflege";

    /// <inheritdoc />
    public override string Description => "Fehlertolerante Suche, Bibliotheks-Check und Eingang für neue Discs.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("6f0c7f0e-4c0b-4f0a-9d53-2a7f3b1c8e61");

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
        =>
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = typeof(Plugin).Namespace + ".Configuration.configPage.html"
            },
            new PluginPageInfo
            {
                Name = "Neue Discs",
                DisplayName = "Neue Discs",
                EmbeddedResourcePath = typeof(Plugin).Namespace + ".Pages.inboxPage.html",
                EnableInMainMenu = true,
                MenuIcon = "inbox"
            },
            new PluginPageInfo
            {
                Name = "Bibliotheks-Check",
                DisplayName = "Bibliotheks-Check",
                EmbeddedResourcePath = typeof(Plugin).Namespace + ".Pages.libraryCheckPage.html",
                EnableInMainMenu = true,
                MenuIcon = "fact_check"
            }
        ];
}
