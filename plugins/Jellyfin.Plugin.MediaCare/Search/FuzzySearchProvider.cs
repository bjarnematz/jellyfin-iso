using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations;
using Jellyfin.Extensions;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Model.Configuration;
using Microsoft.EntityFrameworkCore;

namespace Jellyfin.Plugin.MediaCare.Search;

/// <summary>
/// Finds titles with a similar spelling when no title contains the search term.
/// </summary>
public sealed class FuzzySearchProvider : IInternalSearchProvider, IDisposable
{
    // Below the lowest score of the built-in search
    private const float MaxScore = 40;
    private const int MaxCandidates = 200;

    private static readonly TimeSpan _minIndexAge = TimeSpan.FromSeconds(30);
    private static readonly Guid _placeholderId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    private readonly IDbContextFactory<JellyfinDbContext> _dbProvider;
    private readonly IItemTypeLookup _itemTypeLookup;
    private readonly IItemQueryHelpers _queryHelpers;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly SemaphoreSlim _indexLock = new(1, 1);

    private IReadOnlyList<Entry>? _index;
    private DateTime _indexDate;
    private volatile bool _isIndexOutdated;

    /// <summary>
    /// Initializes a new instance of the <see cref="FuzzySearchProvider"/> class.
    /// </summary>
    /// <param name="dbProvider">The database context factory.</param>
    /// <param name="itemTypeLookup">The item type lookup.</param>
    /// <param name="queryHelpers">The shared item query helpers.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="userManager">The user manager.</param>
    public FuzzySearchProvider(
        IDbContextFactory<JellyfinDbContext> dbProvider,
        IItemTypeLookup itemTypeLookup,
        IItemQueryHelpers queryHelpers,
        ILibraryManager libraryManager,
        IUserManager userManager)
    {
        _dbProvider = dbProvider;
        _itemTypeLookup = itemTypeLookup;
        _queryHelpers = queryHelpers;
        _libraryManager = libraryManager;
        _userManager = userManager;

        _libraryManager.ItemAdded += OnItemChanged;
        _libraryManager.ItemUpdated += OnItemChanged;
        _libraryManager.ItemRemoved += OnItemChanged;
    }

    /// <inheritdoc />
    public string Name => "Medienpflege";

    /// <inheritdoc />
    public MetadataPluginType Type => MetadataPluginType.SearchProvider;

    /// <inheritdoc />
    public int Priority => 200;

    /// <inheritdoc />
    public bool CanSearch(SearchProviderQuery query)
        => Plugin.Instance?.Configuration.EnableFuzzySearch != false;

    /// <inheritdoc />
    public async Task<IReadOnlyList<SearchResult>> SearchAsync(SearchProviderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var index = await GetIndexAsync(cancellationToken).ConfigureAwait(false);
        var matcher = new FuzzyMatcher(query.SearchTerm);

        // Apps search for every type on its own. A correctly written movie title must not bring up similar series.
        if (index.Any(e => matcher.IsContainedIn(e.Title)))
        {
            return [];
        }

        var includeTypes = GetTypeNames(query.IncludeItemTypes);
        var excludeTypes = GetTypeNames(query.ExcludeItemTypes);
        var mediaTypes = query.MediaTypes.Select(m => m.ToString()).ToHashSet(StringComparer.Ordinal);
        var scores = index
            .Where(e => includeTypes.Count > 0 ? includeTypes.Contains(e.Type) : !excludeTypes.Contains(e.Type))
            .Where(e => mediaTypes.Count == 0 || (e.MediaType is not null && mediaTypes.Contains(e.MediaType)))
            .Select(e => (e.Id, Score: matcher.GetSimilarity(e.Title) * MaxScore))
            .Where(e => e.Score > 0)
            .GroupBy(e => e.Id)
            .Select(g => (Id: g.Key, Score: g.Max(e => e.Score)))
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.Id)
            .Take(MaxCandidates)
            .ToDictionary(e => e.Id, e => e.Score);
        if (scores.Count == 0)
        {
            return [];
        }

        var allowed = await FilterAsync([.. scores.Keys], query, cancellationToken).ConfigureAwait(false);
        return allowed
            .Select(id => new SearchResult(id, scores[id]))
            .OrderByDescending(r => r.Score)
            .Take(query.Limit ?? MaxCandidates)
            .ToList();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _libraryManager.ItemAdded -= OnItemChanged;
        _libraryManager.ItemUpdated -= OnItemChanged;
        _libraryManager.ItemRemoved -= OnItemChanged;
        _indexLock.Dispose();
    }

    private void OnItemChanged(object? sender, ItemChangeEventArgs e)
        => _isIndexOutdated = true;

    private HashSet<string> GetTypeNames(BaseItemKind[] kinds)
        => kinds
            .Select(k => _itemTypeLookup.BaseItemKindNames.GetValueOrDefault(k))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

    private async Task<IReadOnlyList<Entry>> GetIndexAsync(CancellationToken cancellationToken)
    {
        await _indexLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_index is not null && (!_isIndexOutdated || DateTime.UtcNow - _indexDate < _minIndexAge))
            {
                return _index;
            }

            _isIndexOutdated = false;
            var dbContext = await _dbProvider.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using (dbContext.ConfigureAwait(false))
            {
                var items = await dbContext.BaseItems
                    .AsNoTracking()
                    .Where(e => e.Id != _placeholderId && !e.IsVirtualItem && e.CleanName != null && e.ExtraType == null && e.PrimaryVersionId == null)
                    .Select(e => new { e.Id, e.Type, e.MediaType, e.CleanName, e.OriginalTitle })
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                var index = new List<Entry>(items.Count);
                foreach (var item in items)
                {
                    var name = FuzzyMatcher.Normalize(item.CleanName!);
                    index.Add(new Entry(item.Id, item.Type, item.MediaType, name));

                    var originalTitle = FuzzyMatcher.Normalize(item.OriginalTitle ?? string.Empty);
                    if (originalTitle.Length > 0 && !string.Equals(originalTitle, name, StringComparison.Ordinal))
                    {
                        index.Add(new Entry(item.Id, item.Type, item.MediaType, originalTitle));
                    }
                }

                _index = index;
                _indexDate = DateTime.UtcNow;
                return index;
            }
        }
        catch
        {
            _isIndexOutdated = true;
            throw;
        }
        finally
        {
            _indexLock.Release();
        }
    }

    private async Task<IReadOnlyList<Guid>> FilterAsync(Guid[] ids, SearchProviderQuery query, CancellationToken cancellationToken)
    {
        var dbContext = await _dbProvider.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            var items = dbContext.BaseItems.AsNoTracking().Where(e => ids.Contains(e.Id));
            var hasParent = query.ParentId.HasValue && !query.ParentId.Value.IsEmpty();
            if (hasParent)
            {
                var parentId = query.ParentId!.Value;
                items = items.Where(e => e.ParentId == parentId || e.Parents!.Any(p => p.ParentItemId == parentId));
            }

            if (query.UserId.HasValue && !query.UserId.Value.IsEmpty() && _userManager.GetUserById(query.UserId.Value) is { } user)
            {
                var access = new InternalItemsQuery(user)
                {
                    IncludeItemTypes = query.IncludeItemTypes,
                    ExcludeItemTypes = query.ExcludeItemTypes,
                    IncludeItemsByName = !hasParent
                };
                _libraryManager.ConfigureUserAccess(access, user);
                items = _queryHelpers.ApplyAccessFiltering(dbContext, items, access);
            }

            return await items.Select(e => e.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record Entry(Guid Id, string Type, string? MediaType, string Title);
}
