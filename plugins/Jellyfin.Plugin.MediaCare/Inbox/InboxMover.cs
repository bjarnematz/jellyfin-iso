using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// Moves discs into the library and back. Nothing is ever copied, overwritten or deleted.
/// </summary>
public partial class InboxMover
{
    private readonly Lock _lock = new();
    private readonly JsonStore<MoveHistory> _history;
    private readonly IFileSystem _fileSystem;
    private readonly ILogger<InboxMover> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="InboxMover"/> class.
    /// </summary>
    /// <param name="history">The store of the moves.</param>
    /// <param name="fileSystem">The file system.</param>
    /// <param name="logger">The logger.</param>
    public InboxMover(JsonStore<MoveHistory> history, IFileSystem fileSystem, ILogger<InboxMover> logger)
    {
        _history = history;
        _fileSystem = fileSystem;
        _logger = logger;
    }

    /// <summary>
    /// Gets the path which a disc will have in the library.
    /// </summary>
    /// <param name="request">The confirmed data.</param>
    /// <param name="isBluray">Whether the disc is a Blu-ray.</param>
    /// <param name="seriesFolder">The folder of the series if it is in the library already.</param>
    /// <returns>The path.</returns>
    public string GetTarget(MoveRequest request, bool isBluray, string? seriesFolder)
    {
        ArgumentNullException.ThrowIfNull(request);

        var extension = Directory.Exists(request.Path) ? string.Empty : Path.GetExtension(request.Path).ToLowerInvariant();
        var name = GetValidName(request.Name) + (request.Year is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({request.Year})"));

        // With the id, the server doesn't have to guess the title a second time
        var id = request.TmdbId is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" [tmdbid-{request.TmdbId}]");
        if (!request.IsSeries)
        {
            var folder = Path.Join(request.LibraryFolder, name + id);
            if (Path.Exists(folder))
            {
                // The movie is there on another disc
                name += isBluray ? " - Blu-ray" : " - DVD";
                folder = Path.Join(request.LibraryFolder, name + id);
            }

            if (Path.Exists(folder))
            {
                throw new InboxException($"„{folder}“ gibt es schon.");
            }

            return extension.Length == 0 ? folder : Path.Join(folder, name + extension);
        }

        if (request.Season is not { } season || request.Disc is not { } disc)
        {
            throw new InboxException("Bei Serien werden Staffel und Disc-Nummer gebraucht.");
        }

        seriesFolder ??= Path.Join(request.LibraryFolder, name + id);
        var seasonFolder = Directory.Exists(seriesFolder)
            ? Directory.EnumerateDirectories(seriesFolder).FirstOrDefault(d =>
                SeasonRegex().Match(Path.GetFileName(d)) is { Success: true } match
                    && int.Parse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) == season)
            : null;
        seasonFolder ??= Path.Join(seriesFolder, string.Create(CultureInfo.InvariantCulture, $"Staffel {season}"));

        // The server counts the episodes through the discs of a season, unless a name has the number
        var discName = string.Create(CultureInfo.InvariantCulture, $"Disk {disc}")
            + (request.FirstEpisode is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" E{request.FirstEpisode:D2}"));
        if (Directory.Exists(seasonFolder)
            && Directory.EnumerateFileSystemEntries(seasonFolder).Any(e => DiscName.Parse("- " + Path.GetFileNameWithoutExtension(e)).Disc == disc))
        {
            throw new InboxException(string.Create(CultureInfo.InvariantCulture, $"Disk {disc} gibt es in „{seasonFolder}“ schon."));
        }

        return Path.Join(seasonFolder, discName + extension);
    }

    /// <summary>
    /// Moves a disc.
    /// </summary>
    /// <param name="source">The path in the inbox.</param>
    /// <param name="target">The path in the library.</param>
    /// <returns>The record of the move.</returns>
    public MoveRecord Move(string source, string target)
    {
        lock (_lock)
        {
            var createdFolders = MoveEntry(source, target);
            var record = new MoveRecord(Guid.NewGuid(), DateTime.UtcNow, source, target, createdFolders);
            _history.Update(h => h.Moves = [.. h.Moves, record]);
            _logger.LogInformation("Moved {Source} to {Target}", source, target);
            return record;
        }
    }

    /// <summary>
    /// Moves a disc back into the inbox.
    /// </summary>
    /// <param name="id">The id of the move.</param>
    /// <returns>The record of the move.</returns>
    public MoveRecord Undo(Guid id)
    {
        lock (_lock)
        {
            var record = _history.Load().Moves.FirstOrDefault(m => m.Id.Equals(id) && m.UndoneAt is null)
                ?? throw new InboxException("Dieser Vorgang wurde schon zurückgenommen.");
            MoveEntry(record.Target, record.Source);
            foreach (var folder in record.CreatedFolders)
            {
                // The server or the user may have added files since then
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    Directory.Delete(folder);
                }
            }

            var undone = record with { UndoneAt = DateTime.UtcNow };
            _history.Update(h => h.Moves = h.Moves.Select(m => m.Id.Equals(id) ? undone : m).ToList());
            _logger.LogInformation("Moved {Target} back to {Source}", record.Target, record.Source);
            return undone;
        }
    }

    private static List<string> MoveEntry(string source, string target)
    {
        if (!Path.Exists(source))
        {
            throw new InboxException($"„{source}“ gibt es nicht mehr.");
        }

        if (Path.Exists(target))
        {
            throw new InboxException($"„{target}“ gibt es schon.");
        }

        var createdFolders = new List<string>();
        try
        {
            var parent = Path.GetDirectoryName(target)!;
            for (var folder = parent; !Directory.Exists(folder); folder = Path.GetDirectoryName(folder)!)
            {
                createdFolders.Add(folder);
            }

            Directory.CreateDirectory(parent);
            if (Directory.Exists(source))
            {
                Directory.Move(source, target);
            }
            else
            {
                // Between two drives, moving a file would silently become copying it, which takes minutes
                // and leaves half a disc behind when it is interrupted. Folders can't be moved then.
                EnsureSameDrive(Path.GetDirectoryName(source)!, parent);
                File.Move(source, target, false);
            }

            return createdFolders;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var folder in createdFolders.Where(Directory.Exists))
            {
                Directory.Delete(folder);
            }

            throw new InboxException(
                ex is UnauthorizedAccessException
                    ? "Jellyfin darf dort nicht schreiben. Der Benutzer „jellyfin“ braucht Schreibrechte für den Eingang und die Bibliothek."
                    : "Das Verschieben hat nicht geklappt. Der Eingang und die Bibliothek müssen auf demselben Laufwerk liegen.",
                ex);
        }
    }

    private static void EnsureSameDrive(string source, string target)
    {
        var name = ".mediacare-" + Guid.NewGuid().ToString("N");
        var probe = Directory.CreateDirectory(Path.Join(source, name)).FullName;
        try
        {
            var moved = Path.Join(target, name);
            Directory.Move(probe, moved);
            probe = moved;
        }
        finally
        {
            Directory.Delete(probe);
        }
    }

    private string GetValidName(string name)
    {
        // Colons are common in titles, but Windows and network shares don't allow them
        name = _fileSystem.GetValidFilename(ColonRegex().Replace(name, " - ").Replace('/', ' ').Replace('\\', ' ')).Trim(' ', '.');
        return name.Length > 0 ? name : throw new InboxException("Der Name fehlt.");
    }

    [GeneratedRegex(@"^(?:Season[ ._-]*|Staffel[ ._-]*|S)(\d{1,4})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonRegex();

    [GeneratedRegex(@"\s*:\s*")]
    private static partial Regex ColonRegex();
}
