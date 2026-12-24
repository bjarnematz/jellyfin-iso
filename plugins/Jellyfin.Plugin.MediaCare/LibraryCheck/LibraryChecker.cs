using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Jellyfin.Data.Enums;
using Jellyfin.Extensions;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;

namespace Jellyfin.Plugin.MediaCare.LibraryCheck;

/// <summary>
/// Looks for problems in the library. It only reads.
/// </summary>
public partial class LibraryChecker
{
    private const int MaxNamesInDetails = 5;

    private readonly ILibraryManager _libraryManager;
    private readonly IDiscInspector _discInspector;
    private readonly ILocalizationManager _localizationManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryChecker"/> class.
    /// </summary>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="discInspector">The disc inspector.</param>
    /// <param name="localizationManager">The localization manager.</param>
    public LibraryChecker(ILibraryManager libraryManager, IDiscInspector discInspector, ILocalizationManager localizationManager)
    {
        _libraryManager = libraryManager;
        _discInspector = discInspector;
        _localizationManager = localizationManager;
    }

    /// <summary>
    /// Checks all movies and series.
    /// </summary>
    /// <param name="language">The ISO 639-2 code of the language in which everything should be available.</param>
    /// <param name="progress">The progress in percent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The problems and the number of checked videos.</returns>
    public (IReadOnlyList<LibraryProblem> Problems, int Count) Check(string language, IProgress<double> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);

        var videos = GetItems(BaseItemKind.Movie, BaseItemKind.Episode).OfType<Video>().Where(v => v.PrimaryVersionId is null).ToList();
        var series = GetItems(BaseItemKind.Series);
        var problems = new List<LibraryProblem>();
        var withoutLanguage = new List<Video>();
        var checkedPaths = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < videos.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var versions = videos[i].GetAllVersions();
            var isPlayable = true;
            foreach (var version in versions)
            {
                // The episodes of a disc share its path
                var path = DiscTitlePath.GetPhysicalPath(version.Path);
                if (path is null || !checkedPaths.Add(path))
                {
                    continue;
                }

                var problem = CheckFile(version, path);
                if (problem is not null)
                {
                    problems.Add(problem);
                    isPlayable = false;
                }
            }

            if (isPlayable && !versions.Any(v => HasLanguage(v, language)))
            {
                withoutLanguage.Add(videos[i]);
            }

            progress.Report(100.0 * (i + 1) / videos.Count);
        }

        // One problem at a time, a broken file may be replaced anyway
        var broken = problems.SelectMany(p => p.Items).Select(i => i.Id).ToHashSet();
        problems.AddRange(videos
            .OfType<Movie>()
            .Where(m => !broken.Contains(m.Id) && !m.HasProviderId(MetadataProvider.Tmdb) && !m.HasProviderId(MetadataProvider.Imdb))
            .Concat(series.Where(s => !s.HasProviderId(MetadataProvider.Tmdb) && !s.HasProviderId(MetadataProvider.Imdb) && !s.HasProviderId(MetadataProvider.Tvdb)))
            .Select(i => CreateProblem(LibraryProblemKind.Unidentified, null, [i])));

        problems.AddRange(GroupBySeries(
            LibraryProblemKind.EpisodeWithoutNumber,
            videos.OfType<Episode>().Where(e => e.IndexNumber is null)));
        problems.AddRange(GroupBySeries(LibraryProblemKind.LanguageMissing, withoutLanguage));

        problems.AddRange(FindDuplicates(videos.OfType<Movie>().ToList())
            .Select(g => CreateProblem(LibraryProblemKind.Duplicate, null, g)));
        problems.AddRange(videos
            .OfType<Episode>()
            .Where(e => e.IndexNumber is not null && e.ParentIndexNumber is not null && !e.SeriesId.IsEmpty())
            .GroupBy(e => (e.SeriesId, e.ParentIndexNumber, e.IndexNumber))
            .Where(g => g.Count() > 1)
            .Select(g => CreateProblem(
                LibraryProblemKind.Duplicate,
                string.Create(CultureInfo.InvariantCulture, $"Staffel {g.Key.ParentIndexNumber} Folge {g.Key.IndexNumber}"),
                g.ToList<BaseItem>())));

        return (
            problems.OrderBy(p => p.Kind).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            videos.Count);
    }

    /// <summary>
    /// Finds movies which are in the library more than once.
    /// </summary>
    /// <param name="movies">The movies.</param>
    /// <returns>The groups of the same movie.</returns>
    internal static IReadOnlyList<IReadOnlyList<BaseItem>> FindDuplicates(IReadOnlyList<BaseItem> movies)
    {
        // The id is reliable. Without one, only the name and year are left.
        var groups = movies
            .Where(m => m.HasProviderId(MetadataProvider.Tmdb))
            .GroupBy(m => m.GetProviderId(MetadataProvider.Tmdb), StringComparer.Ordinal)
            .Select(g => g.ToList())
            .ToList();
        foreach (var movie in movies.Where(m => !m.HasProviderId(MetadataProvider.Tmdb)))
        {
            var group = groups.Find(g => g.Exists(m => IsSameName(m, movie)));
            if (group is null)
            {
                groups.Add([movie]);
            }
            else
            {
                group.Add(movie);
            }
        }

        return groups.Where(g => g.Count > 1).ToList();
    }

    private static bool IsSameName(BaseItem first, BaseItem second)
        => (first.ProductionYear is null || second.ProductionYear is null || Math.Abs(first.ProductionYear.Value - second.ProductionYear.Value) <= 1)
            && string.Equals(NormalizeName(first.Name), NormalizeName(second.Name), StringComparison.Ordinal);

    [GeneratedRegex(@"\s*\(\d{4}\)$")]
    private static partial Regex YearRegex();

    // Without metadata, the name is the one of the folder including the year
    private static string NormalizeName(string name)
        => string.Concat(YearRegex().Replace(name, string.Empty).Replace("ß", "ss", StringComparison.Ordinal).RemoveDiacritics().Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private static IEnumerable<LibraryProblem> GroupBySeries(LibraryProblemKind kind, IEnumerable<Video> videos)
        => videos
            .GroupBy(v => v is Episode episode && !episode.SeriesId.IsEmpty() ? episode.SeriesId : v.Id)
            .Select(g =>
            {
                var items = g.ToList<BaseItem>();
                var details = items[0] is Episode
                    ? string.Join(", ", items.Take(MaxNamesInDetails).Select(GetEpisodeName))
                        + (items.Count > MaxNamesInDetails ? string.Create(CultureInfo.InvariantCulture, $" und {items.Count - MaxNamesInDetails} weitere") : string.Empty)
                    : null;
                return CreateProblem(kind, details, items);
            });

    private static string GetEpisodeName(BaseItem item)
        => item is { ParentIndexNumber: { } season, IndexNumber: { } number }
            ? string.Create(CultureInfo.InvariantCulture, $"S{season:D2}E{number:D2}")
            : item.Name;

    private static LibraryProblem CreateProblem(LibraryProblemKind kind, string? details, IReadOnlyList<BaseItem> items)
    {
        var name = items[0] is Episode { SeriesName: { Length: > 0 } seriesName } ? seriesName : items[0].Name;

        if (items[0].ProductionYear is { } year
            && items[0] is not Episode
            && !name.Contains(year.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{name} ({year})");
        }

        return new LibraryProblem(kind, name, details, items.Select(i => new LibraryProblemItem(i.Id, i.Name, DiscTitlePath.GetPhysicalPath(i.Path))).ToList());
    }

    private LibraryProblem? CheckFile(Video video, string path)
    {
        const double Megabyte = 1000 * 1000;

        if (!video.IsFileProtocol)
        {
            return null;
        }

        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return CreateProblem(LibraryProblemKind.Unreadable, "Die Datei fehlt.", [video]);
        }

        if (video.VideoType != VideoType.VideoFile)
        {
            var disc = _discInspector.Inspect(path);
            if (disc is null)
            {
                return CreateProblem(LibraryProblemKind.Unreadable, "Die Disc enthält keinen lesbaren Titel.", [video]);
            }

            if (disc.MissingBytes > 0)
            {
                var size = Math.Max(1, Math.Round(disc.MissingBytes / Megabyte));
                return CreateProblem(LibraryProblemKind.Incomplete, string.Create(CultureInfo.InvariantCulture, $"Es fehlen {size} MB."), [video]);
            }
        }

        return video.GetMediaStreams().Any(s => s.Type == MediaStreamType.Video)
            ? null
            : CreateProblem(LibraryProblemKind.Unreadable, "Es wurde kein Bild gefunden.", [video]);
    }

    private bool HasLanguage(Video video, string language)
    {
        var names = _localizationManager.FindLanguageInfo(language)?.ThreeLetterISOLanguageNames ?? [language];

        // Tracks without a language can't be judged
        return video.GetMediaStreams()
            .Where(s => s.Type == MediaStreamType.Audio)
            .Any(s => string.IsNullOrEmpty(s.Language)
                || string.Equals(s.Language, "und", StringComparison.OrdinalIgnoreCase)
                || names.Contains(s.Language, StringComparison.OrdinalIgnoreCase));
    }

    private IReadOnlyList<BaseItem> GetItems(params BaseItemKind[] kinds)
        => _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = kinds,
            IsVirtualItem = false,
            Recursive = true
        });
}
