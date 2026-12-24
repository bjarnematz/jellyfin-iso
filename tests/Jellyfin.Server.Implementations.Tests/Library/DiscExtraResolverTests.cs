using System;
using System.IO;
using System.Linq;
using Emby.Server.Implementations.Library;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library;

public class DiscExtraResolverTests
{
    [Fact]
    public void Resolve_BlurayFolder_CreatesNamedExtras()
    {
        var extras = Resolve(new Movie { Path = "/movies/Movie (2018)", VideoType = VideoType.BluRay });

        Assert.Equal(["/movies/Movie (2018)#title=5.disc", "/movies/Movie (2018)#title=7.disc"], extras.Select(e => e.Path));
        Assert.Equal(["Extra 1 (13 min)", "Extra 2 (1 min)"], extras.Select(e => e.Name));
        Assert.All(extras, e => Assert.Equal(ExtraType.Unknown, e.ExtraType));
        Assert.All(extras, e => Assert.Equal(VideoType.BluRay, e.VideoType));
    }

    [Fact]
    public void Resolve_SecondDisc_NumbersContinue()
    {
        var extras = Resolve(new Movie
        {
            Path = "/movies/Movie/Movie cd1.iso",
            VideoType = VideoType.Iso,
            AdditionalParts = ["/movies/Movie/Movie cd2.iso"],
            LocalAlternateVersions = ["/movies/Movie/Movie - 4K.mkv"]
        });

        Assert.Equal(["cd1#title=5.iso", "cd1#title=7.iso", "cd2#title=5.iso", "cd2#title=7.iso"], extras.Select(e => Path.GetFileName(e.Path)["Movie ".Length..]));
        Assert.Equal("Extra 4 (1 min)", extras[^1].Name);
        Assert.All(extras, e => Assert.Equal(IsoType.Dvd, e.IsoType));
    }

    [Theory]
    [InlineData("/movies/Movie.mkv", VideoType.VideoFile)]
    [InlineData("/tv/Disc 1#title=3.iso", VideoType.Iso)]
    public void Resolve_NoDisc_ReturnsNothing(string path, VideoType videoType)
        => Assert.Empty(Resolve(new Movie { Path = path, VideoType = videoType }));

    private static Video[] Resolve(Video owner)
    {
        var finder = new Mock<IDiscExtraFinder>();
        finder.Setup(f => f.GetExtras(It.IsAny<string>()))
            .Returns([new DiscExtra(5, TimeSpan.FromSeconds(784)), new DiscExtra(7, TimeSpan.FromSeconds(46))]);
        var localization = new Mock<ILocalizationManager>();
        localization.Setup(l => l.GetServerLocalizedString("NameExtraNumbered")).Returns("{0} {1}");
        localization.Setup(l => l.GetServerLocalizedString("NameExtraUnknown")).Returns("Extra");

        return new DiscExtraResolver(finder.Object, localization.Object).Resolve(owner).ToArray();
    }
}
