using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Emby.Server.Implementations.Library.Validators;

/// <summary>
/// Creates a collection for each series of audiobooks.
/// </summary>
public class AudioBookSeriesPostScanTask : ILibraryPostScanTask
{
    private readonly ILibraryManager _libraryManager;
    private readonly ICollectionManager _collectionManager;
    private readonly IServerConfigurationManager _configurationManager;
    private readonly ILogger<AudioBookSeriesPostScanTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudioBookSeriesPostScanTask"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="collectionManager">The collection manager.</param>
    /// <param name="configurationManager">The configuration manager.</param>
    /// <param name="logger">The logger.</param>
    public AudioBookSeriesPostScanTask(
        ILibraryManager libraryManager,
        ICollectionManager collectionManager,
        IServerConfigurationManager configurationManager,
        ILogger<AudioBookSeriesPostScanTask> logger)
    {
        _configurationManager = configurationManager;
        _libraryManager = libraryManager;
        _collectionManager = collectionManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (!_configurationManager.Configuration.CreateAudioBookSeriesCollections)
        {
            return;
        }

        var series = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.AudioBook],
                IsVirtualItem = false,
                Recursive = true
            })
            .OfType<AudioBook>()
            .Where(i => !string.IsNullOrEmpty(i.SeriesName))
            .GroupBy(i => i.SeriesName, StringComparer.OrdinalIgnoreCase)
            .Where(i => i.Count() > 1)
            .ToList();
        if (series.Count == 0)
        {
            progress.Report(100);
            return;
        }

        var collections = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.BoxSet],
            CollapseBoxSetItems = false,
            Recursive = true
        }).OfType<BoxSet>().ToList();

        for (var i = 0; i < series.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await UpdateCollection(series[i].Key, series[i].ToList(), collections).ConfigureAwait(false);
            progress.Report(100.0 * (i + 1) / series.Count);
        }
    }

    private async Task UpdateCollection(string name, List<AudioBook> books, List<BoxSet> collections)
    {
        try
        {
            var collection = collections.Find(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            if (collection is null)
            {
                collection = await _collectionManager.CreateCollectionAsync(new CollectionCreationOptions { Name = name }).ConfigureAwait(false);

                // The name used for sorting starts with the number of the book
                collection.DisplayOrder = nameof(ItemSortBy.SortName);
                await collection.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, CancellationToken.None).ConfigureAwait(false);
            }

            var existing = collection.GetLinkedChildren().Select(i => i.Id).ToHashSet();
            var missing = books.Where(i => !existing.Contains(i.Id)).OrderBy(i => i.IndexNumber).Select(i => i.Id).ToList();
            if (missing.Count > 0)
            {
                await _collectionManager.AddToCollectionAsync(collection.Id, missing).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The collection for the series {Name} can't be updated", name);
        }
    }
}
