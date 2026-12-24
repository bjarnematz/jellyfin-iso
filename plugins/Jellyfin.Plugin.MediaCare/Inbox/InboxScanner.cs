using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MediaBrowser.Controller.MediaEncoding;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// Finds the discs in the inbox.
/// </summary>
public class InboxScanner
{
    private const int MaxDepth = 3;

    private static readonly string[] _imageExtensions = [".iso", ".img"];
    private static readonly string[] _discFolders = ["BDMV", "VIDEO_TS"];
    private static readonly string[] _uploadExtensions = [".filepart", ".part", ".partial", ".tmp", ".crdownload"];

    private static readonly string[] _genericNames = ["CDROM", "DVD", "DVD_VIDEO", "DVDVIDEO", "DVDVOLUME", "LOGICAL_VOLUME_ID", "UNDEFINED", "UNKNOWN"];

    // Every upload program changes the file until the end, even those that reserve the space at the start
    private static readonly TimeSpan _settleTime = TimeSpan.FromMinutes(1);

    private readonly IDiscInspector _discInspector;
    private readonly ConcurrentDictionary<string, (long Size, DateTime ModifiedAt, DiscDescription? Description)> _cache = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="InboxScanner"/> class.
    /// </summary>
    /// <param name="discInspector">The disc inspector.</param>
    public InboxScanner(IDiscInspector discInspector)
    {
        _discInspector = discInspector;
    }

    /// <summary>
    /// Finds all discs.
    /// </summary>
    /// <param name="folder">The path to the inbox.</param>
    /// <returns>The discs.</returns>
    public IReadOnlyList<InboxDisc> GetDiscs(string folder)
        => FindDiscs(new DirectoryInfo(folder), 0)
            .Select(ReadDisc)
            .OrderBy(d => d.Path, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static IEnumerable<FileSystemInfo> FindDiscs(DirectoryInfo folder, int depth)
    {
        foreach (var entry in folder.EnumerateFileSystemInfos().Where(e => !e.Name.StartsWith('.')))
        {
            // Links could lead out of the inbox
            if (entry.LinkTarget is not null)
            {
                continue;
            }

            if (entry is DirectoryInfo child)
            {
                if (child.EnumerateDirectories().Any(d => _discFolders.Contains(d.Name, StringComparer.OrdinalIgnoreCase)))
                {
                    yield return child;
                }
                else if (depth < MaxDepth)
                {
                    foreach (var disc in FindDiscs(child, depth + 1))
                    {
                        yield return disc;
                    }
                }
            }
            else if (_imageExtensions.Contains(entry.Extension, StringComparer.OrdinalIgnoreCase))
            {
                yield return entry;
            }
        }
    }

    private InboxDisc ReadDisc(FileSystemInfo disc)
    {
        const double Gigabyte = 1000 * 1000 * 1000;

        var files = disc is DirectoryInfo folder ? folder.GetFiles("*", SearchOption.AllDirectories) : [(FileInfo)disc];
        var size = files.Sum(f => f.Length);
        var modifiedAt = files.Length == 0 ? disc.LastWriteTimeUtc : files.Max(f => f.LastWriteTimeUtc);
        if (DateTime.UtcNow - modifiedAt < _settleTime || files.Any(f => _uploadExtensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase)))
        {
            // A clock in the future must not block the disc forever
            if (modifiedAt < DateTime.UtcNow + _settleTime)
            {
                return new InboxDisc(disc.FullName, size, false, "Wird noch hochgeladen.");
            }
        }

        if (!_cache.TryGetValue(disc.FullName, out var known) || known.Size != size || known.ModifiedAt != modifiedAt)
        {
            known = (size, modifiedAt, _discInspector.Inspect(disc.FullName));
            _cache[disc.FullName] = known;
        }

        if (known.Description is not { } description)
        {
            return new InboxDisc(disc.FullName, size, false, "Enthält keinen lesbaren Titel. Entweder fehlt noch ein Teil oder die Disc ist verschlüsselt.");
        }

        var name = DiscName.Parse(disc is DirectoryInfo ? disc.Name : Path.GetFileNameWithoutExtension(disc.Name));
        var episodeCount = description.Episodes.Sum(e => e.EpisodeCount);
        var isReady = description.MissingBytes == 0;
        return new InboxDisc(
            disc.FullName,
            size,
            isReady,
            isReady ? null : string.Create(CultureInfo.GetCultureInfo("de-DE"), $"Es fehlen noch {Math.Max(0.01, description.MissingBytes / Gigabyte):0.##} GB."))
        {
            IsBluray = description.IsBluray,
            IsSeries = episodeCount > 1 || name.Season is not null,
            RunTime = description.Duration,
            EpisodeCount = episodeCount,
            AudioLanguages = description.AudioLanguages,
            SubtitleLanguages = description.SubtitleLanguages,
            Names = description.Name is null || _genericNames.Contains(description.Name, StringComparer.OrdinalIgnoreCase) ? [name] : [name, DiscName.Parse(description.Name)]
        };
    }
}
