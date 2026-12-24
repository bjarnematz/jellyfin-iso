using System;
using System.Collections.Generic;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using MediaBrowser.Providers.Plugins.Audnexus.Configuration;

namespace MediaBrowser.Providers.Plugins.Audnexus;

/// <summary>
/// Metadata and covers for audiobooks from Audible.
/// </summary>
public class AudnexusPlugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// The name which is shown in the settings of a library.
    /// </summary>
    public const string ProviderName = "Audible (Audnexus)";

    /// <summary>
    /// The key of the Audible id.
    /// </summary>
    public const string ProviderIdKey = "Audible";

    /// <summary>
    /// Initializes a new instance of the <see cref="AudnexusPlugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">The application paths.</param>
    /// <param name="xmlSerializer">The XML serializer.</param>
    public AudnexusPlugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static AudnexusPlugin? Instance { get; private set; }

    /// <inheritdoc />
    public override Guid Id => new("6f0e1c3a-52d7-4b69-9a55-3c1f5a0b7e21");

    /// <inheritdoc />
    public override string Name => ProviderName;

    /// <inheritdoc />
    public override string Description => "Get metadata and covers for audiobooks from Audible.";

    /// <inheritdoc />
    public override string ConfigurationFileName => "Jellyfin.Plugin.Audnexus.xml";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = Name,
            EmbeddedResourcePath = GetType().Namespace + ".Configuration.config.html"
        };
    }
}
