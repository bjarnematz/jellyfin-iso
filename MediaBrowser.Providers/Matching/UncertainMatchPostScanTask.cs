using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace MediaBrowser.Providers.Matching;

/// <summary>
/// Marks the items with uncertain matches with a tag, so that they can be found with every client.
/// </summary>
public class UncertainMatchPostScanTask : ILibraryPostScanTask
{
    /// <summary>
    /// The tag of the items.
    /// </summary>
    public const string Tag = "Metadaten prüfen";

    private readonly ILibraryManager _libraryManager;
    private readonly UncertainMatchStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="UncertainMatchPostScanTask"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="store">The uncertain matches.</param>
    public UncertainMatchPostScanTask(ILibraryManager libraryManager, UncertainMatchStore store)
    {
        _libraryManager = libraryManager;
        _store = store;
    }

    /// <inheritdoc />
    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        _store.Save();

        var paths = _store.GetAll().Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
        var tagged = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Audio, BaseItemKind.AudioBook],
            Tags = [Tag],
            Recursive = true
        });

        foreach (var item in tagged.Where(i => !paths.Contains(i.Path)))
        {
            item.Tags = item.Tags.Where(i => !string.Equals(i, Tag, StringComparison.OrdinalIgnoreCase)).ToArray();
            await item.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
        }

        foreach (var path in paths.Except(tagged.Select(i => i.Path)))
        {
            if (_libraryManager.FindByPath(path, false) is { } item)
            {
                item.AddTag(Tag);
                await item.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
            }
        }

        progress.Report(100);
    }
}
