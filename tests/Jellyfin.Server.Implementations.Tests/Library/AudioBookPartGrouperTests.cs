using System;
using System.Linq;
using Emby.Server.Implementations.Library.Resolvers.Audio;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library;

public class AudioBookPartGrouperTests
{
    [Fact]
    public void IsSingleBook_SameAlbum_True()
        => Assert.True(AudioBookPartGrouper.IsSingleBook([Part("Anfang.mp3", 70, "Buch"), Part("Ende.mp3", 70, "Buch")]));

    [Fact]
    public void IsSingleBook_DifferentAlbums_False()
        => Assert.False(AudioBookPartGrouper.IsSingleBook([Part("01.mp3", 5, "Buch 1"), Part("02.mp3", 5, "Buch 2")]));

    [Fact]
    public void IsSingleBook_ShortFiles_True()
        => Assert.True(AudioBookPartGrouper.IsSingleBook([Part("01 - Anfang.mp3", 5), Part("02 - Mitte.mp3", 6), Part("03 - Ende.mp3", 7)]));

    [Fact]
    public void IsSingleBook_LongFilesWithTitles_False()
        => Assert.False(AudioBookPartGrouper.IsSingleBook([Part("001 - Die Jagd.mp3", 45), Part("002 - Der Hellseher.mp3", 40), Part("003 - Das leere Grab.mp3", 42)]));

    [Fact]
    public void IsSingleBook_ManyEpisodesWithoutTitles_False()
        => Assert.False(AudioBookPartGrouper.IsSingleBook(Enumerable.Range(1, 200).Select(i => Part($"Folge {i:000}.mp3", 45)).ToList()));

    [Fact]
    public void IsSingleBook_DifferentFormats_False()
        => Assert.False(AudioBookPartGrouper.IsSingleBook([Part("01.mp3", 5), Part("02.m4a", 5)]));

    [Fact]
    public void Sort_NumbersWithoutLeadingZeros_NaturalOrder()
    {
        var sorted = AudioBookPartGrouper.Sort([Part("Teil 10.mp3", 5), Part("Teil 2.mp3", 5), Part("Teil 1.mp3", 5)]);

        Assert.Equal(["/book/Teil 1.mp3", "/book/Teil 2.mp3", "/book/Teil 10.mp3"], sorted.Select(i => i.Path));
    }

    private static AudioBookPart Part(string name, int minutes, string? album = null)
        => new("/book/" + name, 0, new AudioBookPartTags(album, Duration: TimeSpan.FromMinutes(minutes)));
}
