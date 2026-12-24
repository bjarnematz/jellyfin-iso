using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Emby.Naming.AudioBook;

/// <summary>
/// Reads title, series, number, year, author and narrator of an audiobook from its folder and file names.
/// </summary>
/// <remarks>
/// Supported are episodes in a folder per series, such as <c>TKKG/001 - Title.mp3</c>, and books in their own folder,
/// such as <c>Author/Series/Vol 1 - 1994 - Title {Narrator}/</c>.
/// </remarks>
public static partial class AudioBookPathParser
{
    private static readonly HashSet<string> _genericFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Audio", "Audiobook", "Audiobooks", "Books", "Bücher", "Hörbuch", "Hörbücher", "Hörspiel", "Hörspiele", "Kinder", "Serien", "Reihen"
    };

    // "001 - Title", "Folge 12: Title", "12. Title", "007"
    [GeneratedRegex(@"^(?<label>(?:Folge|Episode|Band|Buch|Book|Vol(?:ume)?|Teil|Nr|No)\.?\s*|#\s*)?(?<number>\d{1,4})(?:(?:\s*[-–:_)]\s*|\.\s+|(?<space>\s+))(?<title>\S.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberFirstRegex();

    // "Series - Folge 12 - Title", "Series - 012 - Title", "Series 012 - Title"
    [GeneratedRegex(@"^(?<series>.*?\S)(?:\s*[-–:_]\s*|\s+)(?:(?:Folge|Episode|Band|Nr|Vol(?:ume)?)\.?\s*|#\s*)?(?<number>\d{1,4})\s*[-–:_]\s*(?<title>\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeriesFirstRegex();

    [GeneratedRegex(@"\s*\{(?<narrator>[^{}]+)\}")]
    private static partial Regex NarratorRegex();

    [GeneratedRegex(@"^\(?(?<year>(?:19|20)\d{2})\)?\s*[-–]\s*(?<title>\S.*)$")]
    private static partial Regex YearFirstRegex();

    [GeneratedRegex(@"^(?<title>.*\S)\s*[(\[](?<year>(?:19|20)\d{2})[)\]]$")]
    private static partial Regex YearLastRegex();

    [GeneratedRegex(@"^(?<title>.*?)[\s_\-–,(\[]*(?<![\p{L}\d])(?:CD|DVD|Dis[ck])[\s_\-.]*(?<number>\d{1,3})(?:\s*(?:of|von|/)\s*\d+)?[)\]]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiscRegex();

    /// <summary>
    /// Splits the number of a disc from a name such as <c>CD 1</c> or <c>Title (Disc 2)</c>.
    /// </summary>
    /// <param name="name">The name of a folder or album.</param>
    /// <param name="title">The name without the disc, which can be empty.</param>
    /// <param name="discNumber">The number of the disc.</param>
    /// <returns><c>true</c> if the name contains the number of a disc.</returns>
    public static bool TryParseDisc(string name, out string title, out int discNumber)
    {
        ArgumentNullException.ThrowIfNull(name);

        var match = DiscRegex().Match(name.Trim());
        title = match.Success ? match.Groups["title"].Value.Trim() : name;
        discNumber = match.Success ? ParseNumber(match.Groups["number"]) : 0;
        return match.Success;
    }

    /// <summary>
    /// Parses the names of an audiobook.
    /// </summary>
    /// <param name="name">The name of the folder of the book, or the name of the file without its extension.</param>
    /// <param name="hasOwnFolder">Whether the book has its own folder.</param>
    /// <param name="parentFolders">The names of the folders between the library and the book, the outermost first.</param>
    /// <returns>The result.</returns>
    public static AudioBookPathInfo Parse(string name, bool hasOwnFolder, IReadOnlyList<string> parentFolders)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(parentFolders);

        var title = name.Trim();
        string? narrator = null;
        var narratorMatch = NarratorRegex().Match(title);
        if (narratorMatch.Success)
        {
            narrator = narratorMatch.Groups["narrator"].Value.Trim();
            title = title.Remove(narratorMatch.Index, narratorMatch.Length).Trim();
        }

        var parent = parentFolders.Count > 0 ? parentFolders[^1] : null;
        if (parent is not null && _genericFolderNames.Contains(parent))
        {
            parent = null;
        }

        title = RemovePrefix(title, parent);

        string? series = null;
        int? index = null;
        var match = NumberFirstRegex().Match(title);
        if (match.Success && !IsYear(match.Groups["number"].ValueSpan) && !IsPartOfTitle(match, hasOwnFolder))
        {
            series = parent;
            index = ParseNumber(match.Groups["number"]);
        }
        else if ((match = SeriesFirstRegex().Match(title)).Success && !IsYear(match.Groups["number"].ValueSpan))
        {
            series = match.Groups["series"].Value.Trim();
            index = ParseNumber(match.Groups["number"]);
        }

        if (index.HasValue)
        {
            title = match.Groups["title"].Success ? match.Groups["title"].Value : name.Trim();
        }

        int? year = null;
        match = YearFirstRegex().Match(title);
        if (!match.Success)
        {
            match = YearLastRegex().Match(title);
        }

        if (match.Success)
        {
            year = ParseNumber(match.Groups["year"]);
            title = match.Groups["title"].Value;
        }

        string? author = null;
        if (hasOwnFolder)
        {
            if (index.HasValue || parentFolders.Count > 1)
            {
                series ??= parent;
                author = parentFolders.Count > 1 ? parentFolders[^2] : null;
            }
            else
            {
                author = parent;
            }

            if (author is not null && _genericFolderNames.Contains(author))
            {
                author = null;
            }

            title = RemovePrefix(title, author);
        }

        return new AudioBookPathInfo(title.Trim(), series, index, year, author, narrator);
    }

    /// <summary>
    /// Parses the path of an audiobook.
    /// </summary>
    /// <param name="path">The path of the folder of the book, or of its file.</param>
    /// <param name="hasOwnFolder">Whether the book has its own folder.</param>
    /// <param name="libraryPath">The path of the library folder which contains the book.</param>
    /// <returns>The result.</returns>
    public static AudioBookPathInfo ParsePath(string path, bool hasOwnFolder, string? libraryPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var folders = new List<string>();
        if (!string.IsNullOrEmpty(libraryPath))
        {
            var root = Path.TrimEndingDirectorySeparator(libraryPath);
            var folder = Path.GetDirectoryName(path);
            while (folder is not null && folder.Length > root.Length && folder.StartsWith(root, StringComparison.Ordinal))
            {
                folders.Insert(0, Path.GetFileName(folder));
                folder = Path.GetDirectoryName(folder);
            }
        }

        return Parse(hasOwnFolder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path), hasOwnFolder, folders);
    }

    /// <summary>
    /// Removes the name of the series or author, as in <c>TKKG - 001 - Title</c>.
    /// </summary>
    private static string RemovePrefix(string title, string? prefix)
    {
        if (string.IsNullOrEmpty(prefix) || !title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return title;
        }

        var rest = title.AsSpan(prefix.Length);
        var trimmed = rest.TrimStart(" -–:_,").ToString();

        // "Series" has to end there, and something has to follow
        return trimmed.Length == 0 || trimmed.Length == rest.Length ? title : trimmed;
    }

    /// <summary>
    /// Tells "100 Jahre Einsamkeit" from "001 Der Super-Papagei".
    /// </summary>
    private static bool IsPartOfTitle(Match match, bool hasOwnFolder)
        => match.Groups["space"].Success
            && !match.Groups["label"].Success
            && !match.Groups["number"].ValueSpan.StartsWith("0", StringComparison.Ordinal)
            && (hasOwnFolder || match.Groups["number"].Length < 3);

    private static bool IsYear(ReadOnlySpan<char> number)
        => number.Length == 4 && (number.StartsWith("19", StringComparison.Ordinal) || number.StartsWith("20", StringComparison.Ordinal));

    private static int ParseNumber(Group group)
        => int.Parse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
}
