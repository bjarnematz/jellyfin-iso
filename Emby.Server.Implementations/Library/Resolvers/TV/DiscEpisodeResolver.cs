using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Emby.Naming.Common;
using Emby.Naming.Video;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;

namespace Emby.Server.Implementations.Library.Resolvers.TV;

/// <summary>
/// Creates an episode for every matching title of the discs in a folder.
/// </summary>
/// <remarks>
/// The first episode number of a disc is taken from names like <c>S02E07-E12</c>. Without one, the episodes are counted
/// in the order of the disc numbers, as long as no disc is missing.
/// </remarks>
public partial class DiscEpisodeResolver
{
    private readonly IDiscEpisodeFinder _discEpisodeFinder;
    private readonly IDirectoryService _directoryService;
    private readonly NamingOptions _namingOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscEpisodeResolver"/> class.
    /// </summary>
    /// <param name="discEpisodeFinder">The disc episode finder.</param>
    /// <param name="directoryService">The directory service.</param>
    /// <param name="namingOptions">The naming options.</param>
    public DiscEpisodeResolver(IDiscEpisodeFinder discEpisodeFinder, IDirectoryService directoryService, NamingOptions namingOptions)
    {
        _discEpisodeFinder = discEpisodeFinder;
        _directoryService = directoryService;
        _namingOptions = namingOptions;
    }

    [GeneratedRegex(@"(?<![\p{L}\d])(?:(?:S(?<season>\d{1,4})[ ._-]*)?(?:E|(?:EP|Episoden?|Episodes|Folgen?)[ ._-]*)|(?<season>\d{1,2})x)(?<episode>\d{1,4})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EpisodeRegex();

    [GeneratedRegex(@"(?<![\p{L}\d])(?:S|(?:Season|Staffel)[ ._-]*)(?<season>\d{1,4})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeasonRegex();

    [GeneratedRegex(@"(?:(?<![\p{L}\d])(?:D|(?:DVD|Dis[ck]|CD|BD|Blu-?ray|Vol(?:ume)?|Collection|Box|Part|Teil)[ ._-]*)|(?<=S\d{1,4})D)(?<disc>\d{1,3})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiscRegex();

    /// <summary>
    /// Resolves the discs in a folder.
    /// </summary>
    /// <param name="parent">The folder.</param>
    /// <param name="files">The files and folders in the folder.</param>
    /// <returns>The episodes, and all files which still have to be resolved in another way.</returns>
    public (List<Episode> Episodes, List<FileSystemMetadata> OtherFiles) Resolve(Folder parent, IReadOnlyList<FileSystemMetadata> files)
    {
        var season = parent as Season ?? parent.GetParents().OfType<Season>().FirstOrDefault();
        var series = parent as Series ?? parent.GetParents().OfType<Series>().FirstOrDefault();

        var episodes = new List<Episode>();
        var otherFiles = new List<FileSystemMetadata>();
        var discs = new List<Disc>();
        foreach (var file in files)
        {
            var videoType = GetVideoType(file, season is not null || series is not null);
            if (videoType is null)
            {
                otherFiles.Add(file);
            }
            else
            {
                discs.Add(CreateDisc(file, videoType.Value, season?.IndexNumber, series is not null));
            }
        }

        foreach (var group in discs.GroupBy(d => (d.Series, d.Season)))
        {
            var ordered = group.OrderBy(d => d.Number).ThenBy(d => d.File.Name, StringComparer.OrdinalIgnoreCase).ToList();
            Disc? previous = null;
            int? next = null;
            foreach (var disc in ordered)
            {
                var isFollowing = previous is null
                    ? disc.Number == 1 || (disc.Number is null && ordered.Count == 1)
                    : disc.Number == previous.Number + 1;
                var number = disc.FirstEpisode ?? (previous is null && isFollowing ? 1 : isFollowing ? next : null);
                previous = disc;

                var titles = _discEpisodeFinder.GetEpisodes(disc.File.FullName);

                // A name with an episode number describes a disc with one title well enough
                if (titles.Count == 0 || (titles.Count == 1 && disc.FirstEpisode.HasValue))
                {
                    next = titles.Count == 0 ? null : number + titles[0].EpisodeCount;
                    otherFiles.Add(disc.File);
                    continue;
                }

                for (var i = 0; i < titles.Count; i++)
                {
                    var title = titles[i];
                    var episode = new Episode
                    {
                        Path = DiscTitlePath.Create(disc.File.FullName, disc.File.IsDirectory, title.TitleNumber),
                        Name = string.Create(CultureInfo.InvariantCulture, $"{disc.Name} ({i + 1})"),
                        VideoType = disc.VideoType,
                        IsoType = disc.VideoType == VideoType.Iso ? IsoType.Dvd : null,
                        IsInMixedFolder = true,
                        ParentIndexNumber = disc.Season ?? (number.HasValue ? 1 : null),
                        IndexNumber = number,
                        IndexNumberEnd = title.EpisodeCount > 1 ? number + title.EpisodeCount - 1 : null
                    };

                    if (series is not null)
                    {
                        episode.SeriesId = series.Id;
                        episode.SeriesName = series.Name;
                    }

                    if (season is not null)
                    {
                        episode.SeasonId = season.Id;
                        episode.SeasonName = season.Name;
                    }

                    episodes.Add(episode);
                    number += title.EpisodeCount;
                }

                next = number;
            }
        }

        return (episodes, otherFiles);
    }

    private VideoType? GetVideoType(FileSystemMetadata file, bool isInSeries)
    {
        if (!file.IsDirectory)
        {
            var extension = Path.GetExtension(file.Name.AsSpan());
            return (extension.Equals(".iso", StringComparison.OrdinalIgnoreCase) || extension.Equals(".img", StringComparison.OrdinalIgnoreCase))
                && VideoResolver.Resolve(file.FullName, false, _namingOptions) is { ExtraType: null }
                    ? VideoType.Iso
                    : null;
        }

        // Folders outside of a series are series themselves
        if (!isInSeries || _namingOptions.AllExtrasTypesFolderNames.ContainsKey(file.Name))
        {
            return null;
        }

        foreach (var child in _directoryService.GetFileSystemEntries(file.FullName))
        {
            if (child.IsDirectory && child.Name.Equals("BDMV", StringComparison.OrdinalIgnoreCase))
            {
                return VideoType.BluRay;
            }

            if (child.IsDirectory && child.Name.Equals("VIDEO_TS", StringComparison.OrdinalIgnoreCase))
            {
                return VideoType.Dvd;
            }
        }

        return null;
    }

    private static Disc CreateDisc(FileSystemMetadata file, VideoType videoType, int? parentSeason, bool isInSeries)
    {
        var name = file.IsDirectory ? file.Name : Path.GetFileNameWithoutExtension(file.Name);
        var episode = EpisodeRegex().Match(name);
        var season = SeasonRegex().Match(name);
        var disc = DiscRegex().Matches(name).LastOrDefault();

        // Without a series folder, only the names tell which discs belong together
        var series = string.Empty;
        if (!isInSeries)
        {
            series = disc is null ? name : name.Remove(disc.Index, disc.Length);
            series = SeasonRegex().Replace(EpisodeRegex().Replace(series, string.Empty), string.Empty).Trim().ToUpperInvariant();
        }

        return new Disc(
            file,
            name,
            videoType,
            series,
            GetNumber(episode, "season") ?? GetNumber(season, "season") ?? parentSeason,
            GetNumber(disc, "disc"),
            GetNumber(episode, "episode"));
    }

    private static int? GetNumber(Match? match, string group)
        => match is not null && match.Groups[group].Success
            ? int.Parse(match.Groups[group].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture)
            : null;

    private sealed record Disc(
        FileSystemMetadata File,
        string Name,
        VideoType VideoType,
        string Series,
        int? Season,
        int? Number,
        int? FirstEpisode);
}
