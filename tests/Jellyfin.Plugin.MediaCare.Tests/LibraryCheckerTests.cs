using System.Linq;
using Jellyfin.Plugin.MediaCare.LibraryCheck;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using Xunit;

namespace Jellyfin.Plugin.MediaCare.Tests;

public class LibraryCheckerTests
{
    [Fact]
    public void FindDuplicates_SameIdOrName_AreGrouped()
    {
        BaseItem[] movies =
        [
            CreateMovie("Das Schloss im Himmel", 1986, "10515"),
            CreateMovie("Dune", 1984, "841"),
            CreateMovie("Laputa", 1986, "10515"),
            CreateMovie("Dune", 2021, "438631"),
            CreateMovie("Das Schloß im Himmel (1986)", null, null),
            CreateMovie("Mondbär", 2009, null),
            CreateMovie("Mondbar", 2010, null),
            CreateMovie("Mondbär", 2015, null)
        ];

        var duplicates = LibraryChecker.FindDuplicates(movies);

        Assert.Equal(2, duplicates.Count);
        Assert.Equal(["Das Schloss im Himmel", "Laputa", "Das Schloß im Himmel (1986)"], duplicates[0].Select(m => m.Name));
        Assert.Equal([2009, 2010], duplicates[1].Select(m => m.ProductionYear));
    }

    private static Movie CreateMovie(string name, int? year, string? tmdbId)
    {
        var movie = new Movie { Name = name, ProductionYear = year };
        if (tmdbId is not null)
        {
            movie.SetProviderId(MetadataProvider.Tmdb, tmdbId);
        }

        return movie;
    }
}
