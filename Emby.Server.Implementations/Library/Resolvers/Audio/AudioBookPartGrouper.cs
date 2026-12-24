using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Emby.Naming.AudioBook;

namespace Emby.Server.Implementations.Library.Resolvers.Audio;

/// <summary>
/// Decides which files of a folder form one audiobook.
/// </summary>
/// <remarks>
/// A folder can hold the tracks of one book as well as all episodes of a radio play. The album tag tells them apart.
/// Without it, short numbered files are the tracks of a book, and long files are episodes.
/// </remarks>
public static partial class AudioBookPartGrouper
{
    /// <summary>
    /// Tracks of a CD are rarely longer than this, episodes are rarely shorter.
    /// </summary>
    private static readonly TimeSpan _longestTrack = TimeSpan.FromMinutes(20);

    /// <summary>
    /// Long files with a total duration above this are a series, even if they share the same album.
    /// </summary>
    private static readonly TimeSpan _longestBookWithLongTracks = TimeSpan.FromHours(30);

    private static readonly StringComparer _naturalComparer = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);

    [GeneratedRegex(@"[\d\s\p{P}\p{S}]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonLettersRegex();

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"(?<!\p{L})(?:Folge|Episode)n?(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EpisodeRegex();

    [GeneratedRegex(@"(?<!\p{L})(?:CD|Dis[ck]|Teil|Part|Pt|Kapitel|Chapter|Track|Titel|Abschnitt)[\s._\-]*\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartRegex();

    /// <summary>
    /// Determines whether all files belong to one book.
    /// </summary>
    /// <param name="parts">The files.</param>
    /// <returns><c>true</c> if the files are the parts of one book.</returns>
    public static bool IsSingleBook(IReadOnlyList<AudioBookPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        if (parts.Count < 2)
        {
            return parts.Count == 1;
        }

        // Files with different codecs can't be played as one stream
        if (parts.Select(i => Path.GetExtension(i.Path)).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
        {
            return false;
        }

        var median = GetMedianDuration(parts);
        if (median > _longestTrack && parts.Sum(i => i.Tags.Duration?.TotalHours ?? 0) > _longestBookWithLongTracks.TotalHours)
        {
            return false;
        }

        var albums = parts.Select(i => GetAlbum(i.Tags.Album)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (albums.Count == 1 && albums[0].Length > 0)
        {
            return true;
        }

        if (albums.Count > 1 && !albums.Contains(string.Empty))
        {
            return false;
        }

        if (!HaveDistinctNumbers(parts))
        {
            return false;
        }

        // "Track 1", "Track 2" or "Title 01", "Title 02"
        var names = parts.Select(i => Path.GetFileNameWithoutExtension(i.Path)).ToList();
        if (names.Select(GetLetters).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
        {
            return !EpisodeRegex().IsMatch(names[0]);
        }

        // "01 - The first chapter", "02 - The second chapter"
        return median <= _longestTrack;
    }

    /// <summary>
    /// Splits the files of a folder into books and sorts the parts of each book.
    /// </summary>
    /// <param name="parts">The files.</param>
    /// <returns>The books.</returns>
    public static IReadOnlyList<IReadOnlyList<AudioBookPart>> Group(IReadOnlyList<AudioBookPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        if (IsSingleBook(parts))
        {
            return [Sort(parts)];
        }

        var books = new List<IReadOnlyList<AudioBookPart>>();
        foreach (var group in parts.GroupBy(GetGroupKey, StringComparer.OrdinalIgnoreCase))
        {
            var files = group.ToList();
            if (group.Key.Length > 0 && IsSingleBook(files))
            {
                books.Add(Sort(files));
            }
            else
            {
                books.AddRange(files.Select(i => new[] { i }));
            }
        }

        return books;
    }

    /// <summary>
    /// Sorts the parts of a book.
    /// </summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The parts in playback order.</returns>
    public static IReadOnlyList<AudioBookPart> Sort(IReadOnlyList<AudioBookPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        // Many rips restart the track numbers on every disc without having a disc number
        var hasTrackNumbers = parts.All(i => i.Tags.TrackNumber > 0)
            && parts.Select(i => (i.FolderDisc, i.Tags.DiscNumber, i.Tags.TrackNumber)).Distinct().Count() == parts.Count;

        return parts
            .OrderBy(i => i.FolderDisc)
            .ThenBy(i => hasTrackNumbers ? i.Tags.DiscNumber ?? 0 : 0)
            .ThenBy(i => hasTrackNumbers ? i.Tags.TrackNumber : 0)
            .ThenBy(i => Path.GetFileName(i.Path), _naturalComparer)
            .ToList();
    }

    private static string GetGroupKey(AudioBookPart part)
    {
        var extension = Path.GetExtension(part.Path);
        var album = GetAlbum(part.Tags.Album);
        if (album.Length > 0)
        {
            return $"{extension} album:{album}";
        }

        // Without tags only names like "Title - Part 1" show that a file isn't complete
        var name = Path.GetFileNameWithoutExtension(part.Path);
        var match = PartRegex().Match(name);
        return match.Success ? $"{extension} name:{name.AsSpan(0, match.Index)}" : string.Empty;
    }

    private static string GetAlbum(string? album)
    {
        if (string.IsNullOrWhiteSpace(album))
        {
            return string.Empty;
        }

        return AudioBookPathParser.TryParseDisc(album, out var title, out _) && title.Length > 0 ? title : album.Trim();
    }

    private static string GetLetters(string name)
        => NonLettersRegex().Replace(name, string.Empty);

    /// <summary>
    /// Every part needs its own number, at the same position within the name.
    /// </summary>
    private static bool HaveDistinctNumbers(IReadOnlyList<AudioBookPart> parts)
    {
        var numbers = parts
            .Select(i => (i.FolderDisc, Numbers: NumberRegex().Matches(Path.GetFileNameWithoutExtension(i.Path)).Select(m => m.Value.TrimStart('0')).ToArray()))
            .ToList();
        var count = numbers.Min(i => i.Numbers.Length);

        // The last number is tried first in "1984 - 01", the first one in "01 - Chapter of 1984"
        return count > 0
            && (numbers.Select(i => (i.FolderDisc, i.Numbers[0])).Distinct().Count() == parts.Count
                || numbers.Select(i => (i.FolderDisc, i.Numbers[^1])).Distinct().Count() == parts.Count
                || numbers.Select(i => (i.FolderDisc, string.Join('-', i.Numbers.Take(2)))).Distinct().Count() == parts.Count);
    }

    private static TimeSpan? GetMedianDuration(IReadOnlyList<AudioBookPart> parts)
    {
        var durations = parts.Select(i => i.Tags.Duration).OfType<TimeSpan>().Order().ToList();
        return durations.Count == 0 ? null : durations[durations.Count / 2];
    }
}
