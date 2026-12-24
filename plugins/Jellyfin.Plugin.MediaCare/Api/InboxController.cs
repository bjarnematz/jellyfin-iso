using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.MediaCare.Inbox;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MediaCare.Api;

/// <summary>
/// The inbox for new discs.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("MediaCare/Inbox")]
[Produces("application/json")]
public class InboxController : ControllerBase
{
    private const string TmdbKey = nameof(MediaBrowser.Model.Entities.MetadataProvider.Tmdb);

    private readonly InboxScanner _scanner;
    private readonly TitleMatcher _matcher;
    private readonly InboxMover _mover;
    private readonly JsonStore<MoveHistory> _history;
    private readonly ILibraryManager _libraryManager;
    private readonly ILibraryMonitor _libraryMonitor;
    private readonly ILogger<InboxController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="InboxController"/> class.
    /// </summary>
    /// <param name="scanner">The scanner.</param>
    /// <param name="matcher">The title matcher.</param>
    /// <param name="mover">The mover.</param>
    /// <param name="history">The store of the moves.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="libraryMonitor">The library monitor.</param>
    /// <param name="logger">The logger.</param>
    public InboxController(
        InboxScanner scanner,
        TitleMatcher matcher,
        InboxMover mover,
        JsonStore<MoveHistory> history,
        ILibraryManager libraryManager,
        ILibraryMonitor libraryMonitor,
        ILogger<InboxController> logger)
    {
        _scanner = scanner;
        _matcher = matcher;
        _mover = mover;
        _history = history;
        _libraryManager = libraryManager;
        _libraryMonitor = libraryMonitor;
        _logger = logger;
    }

    /// <summary>
    /// Gets the discs in the inbox.
    /// </summary>
    /// <returns>The state of the inbox.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<InboxState> GetInbox()
        => Run(() => new InboxState(
            GetInboxFolder(),
            _scanner.GetDiscs(GetInboxFolder()),
            GetLibraryFolders(CollectionTypeOptions.movies),
            GetLibraryFolders(CollectionTypeOptions.tvshows),
            _history.Load().Moves.Reverse().Take(20).ToList()));

    /// <summary>
    /// Searches for the title of a disc.
    /// </summary>
    /// <param name="path">The path to the disc.</param>
    /// <param name="isSeries">Whether to search for a series.</param>
    /// <param name="name">The name to search for instead of the names of the disc.</param>
    /// <param name="year">The year for the search by name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The candidates, the most likely one first.</returns>
    [HttpGet("Candidates")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IReadOnlyList<TitleCandidate>>> GetCandidates(
        [FromQuery, Required] string path, [FromQuery] bool isSeries, [FromQuery] string? name, [FromQuery] int? year, CancellationToken cancellationToken)
    {
        try
        {
            var disc = GetDisc(path);
            var names = string.IsNullOrWhiteSpace(name) ? disc.Names : [new DiscName(name.Trim(), year, null, null)];
            return Ok(await _matcher.FindAsync(names, disc.RunTime, isSeries, cancellationToken).ConfigureAwait(false));
        }
        catch (InboxException ex)
        {
            return CreateError(ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return CreateError(new InboxException("TMDb antwortet nicht. Du kannst den Namen von Hand eintragen.", ex));
        }
    }

    /// <summary>
    /// Moves a disc into the library.
    /// </summary>
    /// <param name="request">The confirmed data.</param>
    /// <param name="preview">Whether to only return the target.</param>
    /// <returns>The target.</returns>
    [HttpPost("Move")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<MoveResult> Move([FromBody, Required] MoveRequest request, [FromQuery] bool preview)
        => Run(() =>
        {
            var disc = GetDisc(request.Path);
            if (!disc.IsReady)
            {
                throw new InboxException(disc.Status!);
            }

            var folders = GetLibraryFolders(request.IsSeries ? CollectionTypeOptions.tvshows : CollectionTypeOptions.movies);
            if (!folders.Contains(request.LibraryFolder, StringComparer.Ordinal))
            {
                throw new InboxException("Dieser Ordner gehört zu keiner passenden Bibliothek.");
            }

            var target = _mover.GetTarget(request, disc.IsBluray, request.IsSeries ? FindSeriesFolder(request) : null);
            if (!preview)
            {
                _mover.Move(disc.Path, target);
                if (_libraryManager.FindByPath(request.LibraryFolder, true) is null)
                {
                    // The server only knows library folders which weren't empty at the last scan
                    _libraryManager.QueueLibraryScan();
                }
                else
                {
                    _libraryMonitor.ReportFileSystemChanged(target);
                }
            }

            return new MoveResult(target);
        });

    /// <summary>
    /// Moves a disc back into the inbox.
    /// </summary>
    /// <param name="id">The id of the move.</param>
    /// <returns>The previous path.</returns>
    [HttpPost("Undo/{id}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<MoveResult> Undo([FromRoute] Guid id)
        => Run(() =>
        {
            var record = _mover.Undo(id);
            RemoveFromEmptyLibrary(record);
            _libraryMonitor.ReportFileSystemChanged(record.Target);
            return new MoveResult(record.Source);
        });

    private static bool IsInside(string path, string folder)
        => (Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar)
            .StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    // The server never removes the last items of a library folder, because an empty folder could be a missing drive
    private void RemoveFromEmptyLibrary(MoveRecord record)
    {
        var libraryFolder = _libraryManager.GetVirtualFolders().SelectMany(f => f.Locations).FirstOrDefault(l => IsInside(record.Target, l));
        if (libraryFolder is null || !Directory.Exists(libraryFolder) || Directory.EnumerateFileSystemEntries(libraryFolder).Any())
        {
            return;
        }

        // The outermost folder first, a series takes its seasons and episodes along
        foreach (var path in record.CreatedFolders.Reverse().Append(record.Target))
        {
            if (!Path.Exists(path) && _libraryManager.FindByPath(path, null) is { } item)
            {
                _libraryManager.DeleteItem(item, new DeleteOptions { DeleteFileLocation = false }, true);
            }
        }
    }

    private string GetInboxFolder()
    {
        var folder = Plugin.Instance!.Configuration.InboxFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new InboxException("Es ist noch kein Ordner für den Eingang eingestellt.");
        }

        folder = Path.GetFullPath(folder);
        if (!Directory.Exists(folder))
        {
            throw new InboxException($"Den Ordner „{folder}“ gibt es nicht oder Jellyfin darf ihn nicht lesen.");
        }

        var library = _libraryManager.GetVirtualFolders().SelectMany(f => f.Locations).FirstOrDefault(l => IsInside(folder, l) || IsInside(l, folder));
        return library is null
            ? folder
            : throw new InboxException($"Der Eingang darf nicht in einer Bibliothek liegen und keine enthalten: „{library}“.");
    }

    private List<string> GetLibraryFolders(CollectionTypeOptions type)
        => _libraryManager.GetVirtualFolders()
            .Where(f => f.CollectionType == type || f.CollectionType is null or CollectionTypeOptions.mixed)
            .SelectMany(f => f.Locations)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private InboxDisc GetDisc(string path)
        => _scanner.GetDiscs(GetInboxFolder()).FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.Ordinal))
            ?? throw new InboxException("Die Disc ist nicht mehr im Eingang.");

    private string? FindSeriesFolder(MoveRequest request)
        => request.TmdbId is null
            ? null
            : _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.Series],
                HasAnyProviderId = new Dictionary<string, string> { [TmdbKey] = request.TmdbId.Value.ToString(CultureInfo.InvariantCulture) },
                Recursive = true
            })
            .Select(s => s.Path)
            .FirstOrDefault(p => !string.IsNullOrEmpty(p) && IsInside(p, request.LibraryFolder));

    private ActionResult<T> Run<T>(Func<T> action)
    {
        try
        {
            return Ok(action());
        }
        catch (InboxException ex)
        {
            return CreateError(ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CreateError(new InboxException("Jellyfin kann den Eingang nicht vollständig lesen: " + ex.Message, ex));
        }
    }

    private ObjectResult CreateError(InboxException exception)
    {
        if (exception.InnerException is not null)
        {
            _logger.LogError(exception.InnerException, "Error in the inbox");
        }

        return Conflict(new InboxError(exception.Message));
    }
}
