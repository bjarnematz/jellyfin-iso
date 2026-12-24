using System.IO;
using Jellyfin.Plugin.MediaCare.Inbox;
using Jellyfin.Plugin.MediaCare.LibraryCheck;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.MediaCare;

/// <summary>
/// Registers the services of the plugin.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<LibraryChecker>();
        serviceCollection.AddSingleton<InboxScanner>();
        serviceCollection.AddSingleton<ITitleLookup, TmdbTitleLookup>();
        serviceCollection.AddSingleton<TitleMatcher>();
        serviceCollection.AddSingleton<InboxMover>();
        AddStore<LibraryReport>(serviceCollection, "library-check.json");
        AddStore<MoveHistory>(serviceCollection, "inbox-history.json");
    }

    private static void AddStore<T>(IServiceCollection serviceCollection, string fileName)
        where T : class, new()
        => serviceCollection.AddSingleton(provider =>
            new JsonStore<T>(Path.Join(provider.GetRequiredService<IApplicationPaths>().DataPath, "mediacare", fileName)));
}
