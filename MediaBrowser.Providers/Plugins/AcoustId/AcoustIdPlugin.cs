using System;
using System.Collections.Generic;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using MediaBrowser.Providers.Plugins.AcoustId.Configuration;

namespace MediaBrowser.Providers.Plugins.AcoustId;

/// <summary>
/// Identifies songs by their sound.
/// </summary>
public class AcoustIdPlugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AcoustIdPlugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">The application paths.</param>
    /// <param name="xmlSerializer">The XML serializer.</param>
    public AcoustIdPlugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static AcoustIdPlugin? Instance { get; private set; }

    /// <inheritdoc />
    public override Guid Id => new("d1c5f5f0-7c43-4c0e-8f5c-0f3f3a1f2b64");

    /// <inheritdoc />
    public override string Name => "AcoustID";

    /// <inheritdoc />
    public override string Description => "Identify songs without tags by their sound.";

    /// <inheritdoc />
    public override string ConfigurationFileName => "Jellyfin.Plugin.AcoustId.xml";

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
