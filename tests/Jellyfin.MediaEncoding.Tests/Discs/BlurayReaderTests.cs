using System;
using System.IO;
using System.Linq;
using MediaBrowser.MediaEncoding.Discs;
using Xunit;

namespace Jellyfin.MediaEncoding.Tests.Discs;

public class BlurayReaderTests
{
    private const long Gigabyte = 1_000_000_000;

    [Fact]
    public void SelectMainTitle_LongLoops_AreIgnored()
    {
        var feature = CreateTitle(100, 17, 13, ("00564", 6514, 28 * Gigabyte));
        var loop = CreateTitle(205, 1, 1, Enumerable.Repeat(("00380", 47, Gigabyte / 10), 999).ToArray());
        var introAndLoop = CreateTitle(75, 1, 1, Enumerable.Repeat(("00380", 47, Gigabyte / 10), 301).Prepend(("00379", 10, 1000L)).ToArray());

        Assert.Same(feature, BlurayReader.SelectMainTitle([loop, introAndLoop, feature]));
    }

    [Fact]
    public void SelectMainTitle_StoryboardOfSameLength_PrefersBetterPicture()
    {
        var storyboard = CreateTitle(0, 14, 4, ("00101", 7475, 13 * Gigabyte));
        var feature = CreateTitle(1, 14, 4, ("00001", 7474, 27 * Gigabyte));
        var withoutChapters = CreateTitle(602, 1, 4, ("00001", 7474, 27 * Gigabyte));

        Assert.Same(feature, BlurayReader.SelectMainTitle([storyboard, withoutChapters, feature]));
    }

    [Fact]
    public void SelectMainTitle_RegionalPlaylists_PrefersMostStreams()
    {
        var all = CreateTitle(134, 13, 11, ("00018", 7448, 33 * Gigabyte));
        var regional = CreateTitle(1, 13, 5, ("00018", 7448, 33 * Gigabyte));

        Assert.Same(all, BlurayReader.SelectMainTitle([regional, all]));
    }

    [Fact]
    public void SelectMainTitle_ExtendedVersion_PrefersLongest()
    {
        var theatrical = CreateTitle(1, 20, 8, ("00001", 3000, 15 * Gigabyte), ("00003", 4000, 20 * Gigabyte));
        var extended = CreateTitle(2, 22, 8, ("00001", 3000, 15 * Gigabyte), ("00002", 600, 3 * Gigabyte), ("00003", 4000, 20 * Gigabyte));

        Assert.Same(extended, BlurayReader.SelectMainTitle([theatrical, extended]));
    }

    [Fact]
    public void SelectMainTitle_OnlyLoops_ReturnsNull()
        => Assert.Null(BlurayReader.SelectMainTitle([CreateTitle(1, 1, 1, ("00001", 10, 1000), ("00001", 10, 1000))]));

    [Fact]
    public void GetMissingBytes_ShortAndMissingFiles_AreCounted()
    {
        var path = Directory.CreateTempSubdirectory("jellyfin-bluray-").FullName;
        try
        {
            var clips = Directory.CreateDirectory(Path.Join(path, "BDMV", "CLIPINF")).FullName;
            var streams = Directory.CreateDirectory(Path.Join(path, "BDMV", "STREAM")).FullName;
            foreach (var (name, size) in new[] { ("00001", 32), ("00002", 30), ("00003", 0) })
            {
                var data = new byte[60];
                "HDMV0200"u8.CopyTo(data);
                data[59] = 32;
                File.WriteAllBytes(Path.Join(clips, name + ".clpi"), data);
                if (size > 0)
                {
                    File.WriteAllBytes(Path.Join(streams, name + ".m2ts"), new byte[size * 192]);
                }
            }

            Assert.Equal((2 + 32) * 192, BlurayReader.GetMissingBytes(path));
        }
        finally
        {
            Directory.Delete(path, true);
        }
    }

    [Theory]
    [InlineData("Das Schloss im Himmel", "Das Schloss im Himmel")]
    [InlineData("Alice in Wonderland - Blu-ray\u2122", "Alice in Wonderland")]
    [InlineData("Blu-ray", null)]
    public void ReadName_LibraryInformation_DropsFormat(string name, string? expected)
    {
        var path = Directory.CreateTempSubdirectory("jellyfin-bluray-").FullName;
        try
        {
            var folder = Directory.CreateDirectory(Path.Join(path, "BDMV", "META", "DL")).FullName;
            File.WriteAllText(Path.Join(folder, "bdmt_eng.xml"), "<disclib/>");
            File.WriteAllText(
                Path.Join(folder, "bdmt_deu.xml"),
                $"""<?xml version="1.0" encoding="UTF-8"?><disclib xmlns="urn:BDA:bdmv;disclib"><di:discinfo xmlns:di="urn:BDA:bdmv;discinfo"><di:title><di:name>{name}</di:name></di:title></di:discinfo></disclib>""");

            Assert.Equal(expected, BlurayReader.ReadName(path));
        }
        finally
        {
            Directory.Delete(path, true);
        }
    }

    private static DiscTitle CreateTitle(int number, int chapters, int streams, params (string Clip, int Seconds, long Size)[] clips)
        => new(
            number,
            clips.Select(c => new DiscSegment([c.Clip], 0, c.Size, TimeSpan.FromSeconds(c.Seconds))).ToList(),
            Enumerable.Range(0x1100, streams).Select(id => new DiscStream(id, null, "deu")).ToList(),
            Enumerable.Range(0, chapters).Select(i => TimeSpan.FromSeconds(i)).ToList());
}
