using System;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.MediaCare.Inbox;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.MediaCare.Tests;

public sealed class InboxMoverTests : IDisposable
{
    private readonly string _path = Directory.CreateTempSubdirectory("jellyfin-inbox-").FullName;
    private readonly string _inbox;
    private readonly string _library;
    private readonly InboxMover _mover;

    public InboxMoverTests()
    {
        _inbox = Directory.CreateDirectory(Path.Join(_path, "inbox")).FullName;
        _library = Directory.CreateDirectory(Path.Join(_path, "library")).FullName;
        var fileSystem = new Mock<IFileSystem>();
        fileSystem.Setup(f => f.GetValidFilename(It.IsAny<string>())).Returns((string name) => name);
        _mover = new InboxMover(new JsonStore<MoveHistory>(Path.Join(_path, "data", "history.json")), fileSystem.Object, NullLogger<InboxMover>.Instance);
    }

    public void Dispose() => Directory.Delete(_path, true);

    [Fact]
    public void Move_Image_CanBeUndone()
    {
        var source = CreateImage("NARNIA_3.ISO");
        var request = CreateRequest(source, "Narnia: Die Reise ../auf der Morgenröte", 2010);
        var target = _mover.GetTarget(request, false, null);
        Assert.Equal(
            Path.Join(_library, "Narnia - Die Reise .. auf der Morgenröte (2010) [tmdbid-7]", "Narnia - Die Reise .. auf der Morgenröte (2010).iso"),
            target);

        var record = _mover.Move(source, target);
        Assert.False(File.Exists(source));
        Assert.Equal("disc", File.ReadAllText(target));

        _mover.Undo(record.Id);
        Assert.Equal("disc", File.ReadAllText(source));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_library));
        Assert.Equal([source], Directory.EnumerateFileSystemEntries(_inbox));
        Assert.Throws<InboxException>(() => _mover.Undo(record.Id));
    }

    [Fact]
    public void Undo_FilesOfOthersInFolder_AreKept()
    {
        var source = CreateImage("movie.iso");
        var target = _mover.GetTarget(CreateRequest(source, "Movie", null), false, null);
        var record = _mover.Move(source, target);
        var other = Path.Join(Path.GetDirectoryName(target), "poster.jpg");
        File.WriteAllText(other, "poster");

        _mover.Undo(record.Id);

        Assert.True(File.Exists(source));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void GetTarget_MovieOnOtherDisc_GetsOwnFolder()
    {
        Directory.CreateDirectory(Path.Join(_library, "Movie (2000) [tmdbid-7]"));
        var source = Directory.CreateDirectory(Path.Join(_inbox, "MOVIE", "BDMV")).Parent!.FullName;
        var request = CreateRequest(source, "Movie", 2000);

        var target = _mover.GetTarget(request, true, null);
        Assert.Equal(Path.Join(_library, "Movie (2000) - Blu-ray [tmdbid-7]"), target);

        _mover.Move(source, target);
        Assert.True(Directory.Exists(Path.Join(target, "BDMV")));
        Assert.Throws<InboxException>(() => _mover.GetTarget(request, true, null));
    }

    [Fact]
    public void Move_TargetExists_ChangesNothing()
    {
        var source = CreateImage("movie.iso");
        var target = Path.Join(_library, "other.iso");
        File.WriteAllText(target, "other");

        Assert.Throws<InboxException>(() => _mover.Move(source, target));

        Assert.Equal("other", File.ReadAllText(target));
        Assert.Equal("disc", File.ReadAllText(source));
        Assert.Single(Directory.EnumerateFileSystemEntries(_inbox));
    }

    [Fact]
    public void GetTarget_Series_ContinuesSeason()
    {
        var series = Path.Join(_library, "Familie Feuerstein (1960)");
        Directory.CreateDirectory(Path.Join(series, "Staffel 1"));
        var season = Directory.CreateDirectory(Path.Join(series, "Season 02")).FullName;
        File.WriteAllText(Path.Join(season, "Disk 1.iso"), string.Empty);
        var request = CreateRequest(CreateImage("disc.iso"), "Familie Feuerstein", 1960);
        request.IsSeries = true;
        Assert.Throws<InboxException>(() => _mover.GetTarget(request, false, series));

        request.Season = 2;
        request.Disc = 2;
        Assert.Equal(Path.Join(season, "Disk 2.iso"), _mover.GetTarget(request, false, series));

        request.FirstEpisode = 4;
        Assert.Equal(Path.Join(season, "Disk 2 E04.iso"), _mover.GetTarget(request, false, series));

        request.Season = 3;
        Assert.Equal(Path.Join(_library, "Familie Feuerstein (1960) [tmdbid-7]", "Staffel 3", "Disk 2 E04.iso"), _mover.GetTarget(request, false, null));

        request.Season = 2;
        request.Disc = 1;
        Assert.Throws<InboxException>(() => _mover.GetTarget(request, false, series));
    }

    private MoveRequest CreateRequest(string path, string name, int? year)
        => new() { Path = path, LibraryFolder = _library, Name = name, Year = year, TmdbId = 7 };

    private string CreateImage(string name)
    {
        var path = Path.Join(_inbox, name);
        File.WriteAllText(path, "disc");
        return path;
    }
}
