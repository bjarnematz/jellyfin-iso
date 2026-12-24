using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Emby.Naming.AudioBook;

namespace Emby.Naming.Audio;

/// <summary>
/// Reads the title, the artist and the album of a song from the names of the file and its folders.
/// </summary>
/// <remarks>
/// The usual structure is "Artist/Album (Year)/01 - Title", but the artist can also be part of the other names.
/// </remarks>
public static partial class MusicPathParser
{
    private const string VariousArtists = "Various Artists";

    /// <summary>
    /// The highest number without a leading zero and separator which is a track, so "99 Luftballons" is a title.
    /// </summary>
    private const int HighestPlainTrackNumber = 40;

    private static readonly string[] _variousArtists = ["Various Artists", "Various", "VA", "V.A.", "Verschiedene", "Verschiedene Interpreten", "Diverse", "Sampler", "Compilations", "Soundtracks", "Soundtrack"];

    /// <summary>
    /// Parses the path of a song.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="libraryPath">The path of the library, whose name says nothing about the song.</param>
    /// <returns>The data.</returns>
    public static MusicPathInfo Parse(string path, string? libraryPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var folders = GetFolders(path, libraryPath);
        var info = new MusicPathInfo { Title = string.Empty };
        ParseFolders(folders, info);
        ParseFile(Clean(Path.GetFileNameWithoutExtension(path)), info);

        if (info.AlbumArtist is null && info.Album is not null)
        {
            info.AlbumArtist = info.Artist;
        }

        return info;
    }

    /// <summary>
    /// Determines whether a name stands for several artists.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns><c>true</c> for names such as "Various Artists" or "Sampler".</returns>
    public static bool IsVariousArtists(string name)
        => _variousArtists.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Determines whether a title was not chosen by a person, such as "Track 01".
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns><c>true</c> if the title says nothing about the song.</returns>
    public static bool IsPlaceholder(string? title)
        => string.IsNullOrWhiteSpace(title) || PlaceholderRegex().IsMatch(title);

    private static List<string> GetFolders(string path, string? libraryPath)
    {
        var folder = Path.GetDirectoryName(path) ?? string.Empty;
        var relative = !string.IsNullOrEmpty(libraryPath) && folder.StartsWith(libraryPath, StringComparison.OrdinalIgnoreCase)
            ? folder[libraryPath.Length..]
            : Path.GetFileName(folder);
        return relative.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static void ParseFolders(List<string> folders, MusicPathInfo info)
    {
        if (folders.Count > 0 && AudioBookPathParser.TryParseDisc(folders[^1], out var album, out var disc))
        {
            info.DiscNumber = disc;
            if (album.Length > 0)
            {
                folders[^1] = album;
            }
            else
            {
                folders.RemoveAt(folders.Count - 1);
            }
        }

        if (folders.Count == 0)
        {
            return;
        }

        var name = RemoveQuality(Clean(folders[^1]));
        var parent = folders.Count > 1 ? Clean(folders[^2]) : null;
        var hasYear = TryRemoveYear(ref name, out var year);

        var separator = name.IndexOf(" - ", StringComparison.Ordinal);
        if (separator > 0 && separator + 3 < name.Length)
        {
            var artist = name[..separator].Trim();
            name = name[(separator + 3)..].Trim();
            if (!hasYear)
            {
                TryRemoveYear(ref name, out year);
            }

            SetArtist(artist, info);
            info.Album = name;
        }
        else if (parent is not null)
        {
            SetArtist(parent, info);
            info.Album = name;
        }
        else if (IsVariousArtists(name))
        {
            SetArtist(name, info);
        }
        else
        {
            // A single folder can be an artist, an album or just a collection, which the names of the files have to show
            info.Album = hasYear ? name : null;
            info.AlbumArtist = null;
            if (!hasYear)
            {
                info.Artist = name;
            }
        }

        info.Year = year;
    }

    private static void ParseFile(string name, MusicPathInfo info)
    {
        var isSingleFolder = info.Artist is not null && info.Album is null && info.AlbumArtist is null;
        var folderArtist = info.Artist;

        // "Artist - Album - 01 - Title"
        var match = NumberInMiddleRegex().Match(name);
        if (match.Success)
        {
            info.TrackNumber = int.Parse(match.Groups["number"].ValueSpan, CultureInfo.InvariantCulture);
            info.Artist = match.Groups["artist"].Value.Trim();
            if (match.Groups["album"].Success)
            {
                info.Album ??= match.Groups["album"].Value.Trim();
            }

            info.Title = CleanTitle(match.Groups["title"].Value);
            return;
        }

        match = TrackNumberRegex().Match(name);
        if (match.Success)
        {
            var digits = match.Groups["number"].Value;
            var number = int.Parse(digits, CultureInfo.InvariantCulture);
            var isCertain = match.Groups["separator"].Success || digits[0] == '0';
            if (isCertain || (digits.Length > 1 && number <= HighestPlainTrackNumber && info.Album is not null))
            {
                info.TrackNumber = number;
                if (match.Groups["disc"].Success)
                {
                    info.DiscNumber ??= int.Parse(match.Groups["disc"].ValueSpan, CultureInfo.InvariantCulture);
                }

                name = match.Groups["title"].Value;
            }
        }

        // "Artist - Title". Without an artist in front, the second part belongs to the title, such as "Title - Live".
        var separator = name.IndexOf(" - ", StringComparison.Ordinal);
        if (separator > 0 && separator + 3 < name.Length)
        {
            var artist = name[..separator].Trim();
            var isSameArtist = folderArtist is not null && (IsSameName(artist, folderArtist) || StartsWithName(artist, folderArtist));
            if (isSameArtist || folderArtist is null || isSingleFolder)
            {
                name = name[(separator + 3)..];
                info.Artist = artist;
                if (isSingleFolder && !isSameArtist && info.TrackNumber.HasValue)
                {
                    // The numbered songs of different artists belong to a compilation
                    info.Album = folderArtist;
                    info.AlbumArtist = VariousArtists;
                }
            }
        }
        else if (isSingleFolder)
        {
            // Songs without an artist in a folder. Numbered songs belong to an album.
            if (info.TrackNumber.HasValue)
            {
                info.Album = info.Artist;
                info.Artist = null;
            }
        }

        info.Title = CleanTitle(name);
    }

    private static void SetArtist(string name, MusicPathInfo info)
    {
        if (IsVariousArtists(name))
        {
            info.AlbumArtist = VariousArtists;
            info.Artist = null;
        }
        else
        {
            info.Artist = info.AlbumArtist = name;
        }
    }

    private static bool IsSameName(string first, string second)
        => CultureInfo.InvariantCulture.CompareInfo.Compare(first, second, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreSymbols) == 0;

    /// <summary>
    /// The name in the file can contain guests, such as "Artist feat. Guest".
    /// </summary>
    private static bool StartsWithName(string name, string start)
        => name.Length > start.Length + 1
            && IsSameName(name[..start.Length], start)
            && !char.IsLetterOrDigit(name[start.Length]);

    private static bool TryRemoveYear(ref string name, out int? year)
    {
        var match = YearRegex().Match(name);
        if (!match.Success)
        {
            year = null;
            return false;
        }

        year = int.Parse(match.Groups["year"].ValueSpan, CultureInfo.InvariantCulture);
        name = match.Groups["title"].Value.Trim();
        return true;
    }

    private static string RemoveQuality(string name)
    {
        var result = QualityRegex().Replace(name, string.Empty).Trim();
        return result.Length == 0 ? name : result;
    }

    private static string CleanTitle(string title)
    {
        title = title.Trim();
        var result = VideoAdditionRegex().Replace(title, string.Empty).Trim();
        return result.Length == 0 ? title : result;
    }

    private static string Clean(string name)
        => name.Contains(' ', StringComparison.Ordinal) ? name.Trim() : name.Replace('_', ' ').Trim();

    [GeneratedRegex(@"^(?<artist>.+?)\s+-\s+(?:(?<album>.+?)\s+-\s+)?(?<number>\d{1,3})(?:\s+-\s+|\.\s+)(?<title>.+)$")]
    private static partial Regex NumberInMiddleRegex();

    [GeneratedRegex(@"^(?:(?<disc>\d)[-.](?=\d{2}))?(?<number>\d{1,3})(?:(?<separator>\s*[-.)_–]+\s*)|\s+)(?<title>.*\p{L}.*)$")]
    private static partial Regex TrackNumberRegex();

    [GeneratedRegex(@"^(?:(?<title>.+?)\s*[(\[](?<year>(?:19|20)\d{2})[)\]].*|[(\[]?(?<year>(?:19|20)\d{2})[)\]]?\s*(?:-\s+|(?<=[)\]]\s*))(?<title>.+))$")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"\s*[(\[](?:(?:FLAC|MP3|AAC|ALAC|WEB|CDDA|CD|VBR|CBR|V0|\d{2,3}\s*kbps|kbps|320|256|192|128|24\s*bit|16\s*bit)[\s\-_/,]*)+[)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex QualityRegex();

    [GeneratedRegex(@"\s*[(\[](?:official|offizielles)?\s*(?:music|musik|lyrics?|audio|hd|hq|4k)?\s*(?:video|audio|lyrics?|visualizer|hd|hq|4k)[)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex VideoAdditionRegex();

    [GeneratedRegex(@"^(?:track|titel|title|audio\s*track|unknown|unbekannt|spur|audio)?[\s\d_.\-#]*$", RegexOptions.IgnoreCase)]
    private static partial Regex PlaceholderRegex();
}
