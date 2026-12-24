using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emby.Naming.Common;
using Emby.Server.Implementations.Library.Resolvers.TV;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library;

public class DiscEpisodeResolverTests
{
    [Fact]
    public void Resolve_NumberedDiscs_CountsAcrossDiscs()
    {
        var (episodes, others) = Resolve(
            new Season { IndexNumber = 2, Path = "/tv/Show/Season 2" },
            2,
            "/tv/Show/Season 2/Disc 2.iso",
            "/tv/Show/Season 2/Disc 1.iso",
            "/tv/Show/Season 2/S02E09.mkv");

        Assert.Equal([(2, 1), (2, 2), (2, 3), (2, 4)], episodes.Select(e => (e.ParentIndexNumber!.Value, e.IndexNumber!.Value)));
        Assert.Equal("/tv/Show/Season 2/Disc 1#title=1.iso", episodes[0].Path);
        Assert.Equal("/tv/Show/Season 2/Disc 2#title=2.iso", episodes[3].Path);
        Assert.All(episodes, e => Assert.Equal((VideoType.Iso, IsoType.Dvd, true), (e.VideoType, e.IsoType, e.IsInMixedFolder)));
        Assert.Equal("S02E09.mkv", Assert.Single(others).Name);
    }

    [Theory]
    [InlineData("Show (2020) [DVD 2].iso", null, null)]
    [InlineData("Show (2020) S03E04-E06 [DVD 2].iso", 3, 4)]
    [InlineData("Show Staffel 3 Folgen 4-6.iso", 3, 4)]
    [InlineData("Show 3x04.iso", 3, 4)]
    [InlineData("Show S03D1.iso", 3, 1)]
    [InlineData("Show Season 3.iso", 3, 1)]
    [InlineData("Tom's 2 Shows Collection 1.iso", 1, 1)]
    public void Resolve_SingleDisc_ReadsName(string name, int? season, int? episode)
    {
        var (episodes, _) = Resolve(new Folder { Path = "/tv" }, 2, "/tv/" + name);

        Assert.Equal(2, episodes.Count);
        Assert.Equal(season, episodes[0].ParentIndexNumber);
        Assert.Equal(episode, episodes[0].IndexNumber);
        Assert.Equal(episode + 1, episodes[1].IndexNumber);
    }

    [Fact]
    public void Resolve_MissingDisc_LeavesLaterEpisodesUnnumbered()
    {
        var (episodes, _) = Resolve(new Folder { Path = "/tv" }, 2, "/tv/A Disc 1.iso", "/tv/A Disc 3.iso", "/tv/B Disc 1.iso");

        Assert.Equal([1, 2, null, null, 1, 2], episodes.OrderBy(e => e.Path, StringComparer.Ordinal).Select(e => e.IndexNumber));
    }

    [Fact]
    public void Resolve_OtherImages_AreLeftToOtherResolvers()
    {
        Assert.Single(Resolve(new Folder { Path = "/tv" }, 0, "/tv/Disc 1.iso").OtherFiles);
        Assert.Single(Resolve(new Folder { Path = "/tv" }, 1, "/tv/S01E01.iso").OtherFiles);
    }

    [Theory]
    [InlineData("/tv/Disc 1.iso", false, "/tv/Disc 1#title=12.iso")]
    [InlineData("/tv/Dr. Who 1", true, "/tv/Dr. Who 1#title=12.disc")]
    public void DiscTitlePath_RoundTrips(string discPath, bool isFolder, string expected)
    {
        var path = DiscTitlePath.Create(discPath, isFolder, 12);

        Assert.Equal(expected, path);
        Assert.True(DiscTitlePath.TryParse(path, out var parsedPath, out var number));
        Assert.Equal((discPath, 12), (parsedPath, number));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/tv/Disc 1.iso")]
    [InlineData("/tv/A #title=x.iso")]
    [InlineData("/tv/A #title=1/S01E01.mkv")]
    public void DiscTitlePath_OtherPath_IsUnchanged(string? path)
    {
        Assert.False(DiscTitlePath.IsDiscTitle(path));
        Assert.Equal(path, DiscTitlePath.GetPhysicalPath(path));
    }

    private static (List<Episode> Episodes, List<FileSystemMetadata> OtherFiles) Resolve(Folder parent, int titles, params string[] files)
    {
        var finder = new Mock<IDiscEpisodeFinder>();
        finder.Setup(f => f.GetEpisodes(It.IsAny<string>()))
            .Returns(Enumerable.Range(1, titles).Select(n => new DiscEpisode(n, 1)).ToList());

        return new DiscEpisodeResolver(finder.Object, Mock.Of<IDirectoryService>(), new NamingOptions())
            .Resolve(parent, files.Select(f => new FileSystemMetadata { FullName = f, Name = Path.GetFileName(f) }).ToList());
    }
}
