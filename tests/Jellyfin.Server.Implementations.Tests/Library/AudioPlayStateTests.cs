using System;
using Emby.Server.Implementations.Library;
using Jellyfin.Database.Implementations;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Model.Configuration;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.Library;

public class AudioPlayStateTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(50, false)]
    [InlineData(90, false)]
    [InlineData(91, true)]
    [InlineData(100, true)]
    public void UpdatePlayState_Song_PlayedOnlyNearTheEnd(int percent, bool expected)
    {
        var song = new Audio { RunTimeTicks = TimeSpan.FromMinutes(3).Ticks };
        var data = new UserItemData { Key = "song" };

        var completed = CreateManager().UpdatePlayState(song, data, song.RunTimeTicks.Value * percent / 100);

        Assert.Equal(expected, completed);
        Assert.Equal(expected, data.Played);
        Assert.Equal(0, data.PlaybackPositionTicks);
    }

    [Fact]
    public void UpdatePlayState_AudioBook_KeepsPositionInFirstMinutes()
    {
        var book = new AudioBook { RunTimeTicks = TimeSpan.FromHours(5).Ticks };
        var data = new UserItemData { Key = "book" };
        var position = TimeSpan.FromMinutes(2).Ticks;

        Assert.False(CreateManager().UpdatePlayState(book, data, position));
        Assert.Equal(position, data.PlaybackPositionTicks);
    }

    private static UserDataManager CreateManager()
    {
        var config = new Mock<IServerConfigurationManager>();
        config.Setup(i => i.Configuration).Returns(new ServerConfiguration());
        return new UserDataManager(config.Object, Mock.Of<IDbContextFactory<JellyfinDbContext>>());
    }
}
