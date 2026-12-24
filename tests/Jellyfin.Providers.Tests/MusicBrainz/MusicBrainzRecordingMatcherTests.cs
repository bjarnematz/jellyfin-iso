using System;
using System.Collections.Generic;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Providers.Plugins.MusicBrainz;
using MetaBrainz.MusicBrainz.Interfaces.Entities;
using Moq;
using Xunit;

namespace Jellyfin.Providers.Tests.MusicBrainz;

public class MusicBrainzRecordingMatcherTests
{
    [Theory]
    [InlineData("Killer Queen", "Queen", 180, true)]
    [InlineData("Killer Queen (Remastered 2011)", "Queen", 183, true)]
    [InlineData("Killer Queen", "Queen", 240, false)] // Other version
    [InlineData("Killer Queen", "Travis", 180, false)] // Cover version
    [InlineData("Killer", "Queen", 180, false)]
    public void FindMatch_Recording_Expected(string title, string artist, int seconds, bool isCertain)
    {
        var (match, _) = MusicBrainzRecordingMatcher.FindMatch(CreateInfo(), [CreateRecording(title, artist, seconds)]);

        Assert.Equal(isCertain, match is not null);
    }

    [Fact]
    public void FindRelease_UnknownAlbum_OriginalAlbum()
    {
        var release = MusicBrainzRecordingMatcher.FindRelease(null, [CreateRelease("Greatest Hits", "Compilation"), CreateRelease("Sheer Heart Attack", null)]);

        Assert.Equal("Sheer Heart Attack", release?.Title);
    }

    [Fact]
    public void FindRelease_OtherAlbum_Null()
        => Assert.Null(MusicBrainzRecordingMatcher.FindRelease("Mein Sampler", [CreateRelease("Greatest Hits", "Compilation")]));

    [Fact]
    public void CreateQuery_SpecialCharacters_Escaped()
        => Assert.Equal("recording:(who\\?) AND artist:(ac\\/dc) AND video:false", MusicBrainzRecordingMatcher.CreateQuery(new SongInfo { Name = "Who? (Live)", Artists = ["AC/DC"] }));

    [Theory]
    [InlineData(true, "Killer Queen")]
    [InlineData(false, null)]
    public void Populate_Tags_NotReplaced(bool isIdentifiedByPath, string? expectedName)
    {
        var info = CreateInfo();
        info.IsIdentifiedByPath = isIdentifiedByPath;
        info.Album = "Mein Sampler";
        var result = new MetadataResult<Audio> { Item = new Audio() };

        MusicBrainzTrackProvider.Populate(result, info, CreateRecording("Killer Queen", "Queen", 180));

        Assert.Equal(expectedName, result.Item.Name);
        Assert.Null(result.Item.Album);
        Assert.Equal(isIdentifiedByPath, result.People is not null);
        Assert.True(result.Item.TryGetProviderId(MetadataProvider.MusicBrainzRecording, out _));
    }

    private static SongInfo CreateInfo()
        => new() { Name = "Killer Queen", Artists = ["Queen"], RunTimeTicks = TimeSpan.FromSeconds(181).Ticks };

    private static IRecording CreateRecording(string title, string artist, int seconds)
    {
        var credit = Mock.Of<INameCredit>(i => i.Name == artist && i.Artist == Mock.Of<IArtist>(j => j.Name == artist));
        return Mock.Of<IRecording>(i => !i.Video
            && i.Title == title
            && i.Length == TimeSpan.FromSeconds(seconds)
            && i.ArtistCredit == new List<INameCredit> { credit });
    }

    private static IRelease CreateRelease(string title, string? secondaryType)
        => Mock.Of<IRelease>(i => i.Title == title
            && i.Status == "Official"
            && i.ReleaseGroup == Mock.Of<IReleaseGroup>(j => j.PrimaryType == "Album" && j.SecondaryTypes == (secondaryType == null ? new List<string>() : new List<string> { secondaryType })));
}
