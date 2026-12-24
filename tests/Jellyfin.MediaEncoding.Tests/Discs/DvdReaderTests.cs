using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using MediaBrowser.MediaEncoding.Discs;
using Xunit;

namespace Jellyfin.MediaEncoding.Tests.Discs;

public sealed class DvdReaderTests : IDisposable
{
    private const int SectorSize = 2048;
    private const int TitleSetSector = 4;
    private const int VobSector = 6;
    private const int VideoSectors = 4000;

    private readonly string _path = Directory.CreateTempSubdirectory("jellyfin-dvd-").FullName;

    public void Dispose() => Directory.Delete(_path, true);

    [Fact]
    public void ReadTitles_Image_ReadsStructure()
    {
        const int MenuSector = 20;
        var path = Path.Join(_path, "movie.iso");
        using (var file = File.Create(path))
        {
            file.SetLength((MenuSector + TitleSetSector + VobSector + VideoSectors) * SectorSize);
            file.Position = MenuSector * SectorSize;
            file.Write(CreateMenuInfo());
            file.Position = (MenuSector + TitleSetSector) * SectorSize;
            file.Write(CreateTitleSetInfo());
        }

        AssertMainTitle(DvdReader.SelectMainTitle(DvdReader.ReadTitles(path)), path, (MenuSector + TitleSetSector + VobSector) * SectorSize);
    }

    [Fact]
    public void ReadTitles_Folder_ReadsStructure()
    {
        var folder = Directory.CreateDirectory(Path.Join(_path, "VIDEO_TS")).FullName;
        File.WriteAllBytes(Path.Join(folder, "VIDEO_TS.IFO"), CreateMenuInfo());
        File.WriteAllBytes(Path.Join(folder, "VTS_01_0.IFO"), CreateTitleSetInfo());
        using (var vob = File.Create(Path.Join(folder, "VTS_01_1.VOB")))
        {
            vob.SetLength(VideoSectors * SectorSize);
        }

        AssertMainTitle(DvdReader.SelectMainTitle(DvdReader.ReadTitles(_path)), Path.Join(folder, "VTS_01_1.VOB"), 0);
    }

    [Fact]
    public void ReadTitles_NoDvd_ReturnsEmpty()
    {
        var path = Path.Join(_path, "other.iso");
        File.WriteAllBytes(path, new byte[10 * SectorSize]);

        Assert.Empty(DvdReader.ReadTitles(path));
        Assert.Empty(DvdReader.ReadTitles(_path));
        Assert.Null(DvdReader.SelectMainTitle([]));
    }

    [Theory]
    [InlineData(100, 100, 0)]
    [InlineData(100, 101, 0)]
    [InlineData(100, 97, 3)]
    public void GetMissingBytes_Image_ComparesWithFileSystem(uint volumeSectors, int fileSectors, int missingSectors)
    {
        var volume = new byte[SectorSize];
        "\u0001CD001"u8.CopyTo(volume);
        "NARNIA_3                        "u8.CopyTo(volume.AsSpan(40));
        BinaryPrimitives.WriteUInt32LittleEndian(volume.AsSpan(80), volumeSectors);

        var path = Path.Join(_path, "movie.iso");
        using (var file = File.Create(path))
        {
            file.SetLength(fileSectors * SectorSize);
            file.Position = 16 * SectorSize;
            file.Write(volume);
        }

        Assert.Equal(missingSectors * SectorSize, DvdReader.GetMissingBytes(path));
        Assert.Equal("NARNIA_3", DvdReader.ReadName(path));
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(6, 4)]
    public void GetMissingBytes_Folder_ComparesWithTitleSet(int videoSectors, int missingSectors)
    {
        var info = CreateTitleSetInfo();
        SetUInt32(info, 12, 15);
        File.WriteAllBytes(Path.Join(_path, "VIDEO_TS.IFO"), CreateMenuInfo());
        File.WriteAllBytes(Path.Join(_path, "VTS_01_0.IFO"), info);
        File.WriteAllBytes(Path.Join(_path, "VTS_01_0.BUP"), info);
        File.WriteAllBytes(Path.Join(_path, "VTS_01_1.VOB"), new byte[videoSectors * SectorSize]);
        File.WriteAllBytes(Path.Join(_path, "VTS_02_1.VOB"), new byte[SectorSize]);

        Assert.Equal(missingSectors * SectorSize, DvdReader.GetMissingBytes(_path));
        Assert.Null(DvdReader.ReadName(_path));
    }

    private static void AssertMainTitle(DiscTitle? title, string file, long offset)
    {
        Assert.NotNull(title);
        Assert.Equal(2, title.Number);

        // The leading padding is dropped, the first two cells are continuous, the third one starts a new timeline
        Assert.Equal(TimeSpan.FromSeconds(30), title.Duration);
        Assert.Equal([TimeSpan.Zero, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)], title.Chapters);
        Assert.Equal(2, title.Segments.Count);
        Assert.Equal([file], title.Segments[0].Files);
        Assert.Equal(offset + (101 * SectorSize), title.Segments[0].Start);
        Assert.Equal(2000 * SectorSize, title.Segments[0].Size);
        Assert.Equal(TimeSpan.FromSeconds(20), title.Segments[0].Duration);
        Assert.Equal(offset + (2101 * SectorSize), title.Segments[1].Start);

        Assert.Equal([0x1E0, 0x80, 0x89, 0x21], title.Streams.Select(s => s.Id));
        Assert.Equal(["mpeg2video", "ac3", "dts", "dvd_subtitle"], title.Streams.Select(s => s.Codec));
        Assert.Equal([null, "deu", "jpn", "deu"], title.Streams.Select(s => s.Language));
        Assert.True(title.Streams[3].IsForced);
        Assert.StartsWith("size: 720x576\npalette: 000000, ffffff, ", Encoding.ASCII.GetString(title.Streams[3].ExtraData!), StringComparison.Ordinal);
    }

    private static byte[] CreateMenuInfo()
    {
        var data = new byte[2 * SectorSize];
        "DVDVIDEO-VMG"u8.CopyTo(data);
        SetUInt32(data, 0x1C, 1);
        SetUInt32(data, 0xC4, 1);
        SetUInt16(data, SectorSize, 2);
        for (var i = 0; i < 2; i++)
        {
            var entry = SectorSize + 8 + (i * 12);
            data[entry + 6] = 1;
            data[entry + 7] = (byte)(i + 1);
            SetUInt32(data, entry + 8, TitleSetSector);
        }

        return data;
    }

    private static byte[] CreateTitleSetInfo()
    {
        var data = new byte[3 * SectorSize];
        "DVDVIDEO-VTS"u8.CopyTo(data);
        SetUInt32(data, 0x1C, 2);
        SetUInt32(data, 0xC4, VobSector);
        SetUInt32(data, 0xC8, 1);
        SetUInt32(data, 0xCC, 2);

        // MPEG-2, PAL, 16:9 with German AC-3, Japanese DTS and forced German subtitles
        data[0x200] = 0b0101_1100;
        data[0x203] = 2;
        "de"u8.CopyTo(data.AsSpan(0x206));
        data[0x20C] = 6 << 5;
        "ja"u8.CopyTo(data.AsSpan(0x20E));
        data[0x255] = 1;
        "de"u8.CopyTo(data.AsSpan(0x258));
        data[0x25B] = 9;

        // Chapters: one for the first title, four for the second
        const int Chapters = SectorSize;
        SetUInt16(data, Chapters, 2);
        SetUInt32(data, Chapters + 4, 35);
        SetUInt32(data, Chapters + 8, 16);
        SetUInt32(data, Chapters + 12, 20);
        SetUInt16(data, Chapters + 16, 1);
        SetUInt16(data, Chapters + 18, 1);
        for (var i = 0; i < 4; i++)
        {
            SetUInt16(data, Chapters + 20 + (i * 4), 2);
            SetUInt16(data, Chapters + 22 + (i * 4), (ushort)(i + 1));
        }

        const int Chains = 2 * SectorSize;
        SetUInt16(data, Chains, 2);
        SetUInt32(data, Chains + 12, 0x20);
        SetUInt32(data, Chains + 20, 0x200);
        WriteChain(data, Chains + 0x20, [(0, 99, 1, 5)]);
        WriteChain(data, Chains + 0x200, [(100, 100, 2, 15), (101, 1100, 3, 10), (1101, 2100, 3, 10), (2101, 3100, 4, 10)]);
        return data;
    }

    private static void WriteChain(byte[] data, int chain, (uint First, uint Last, ushort Vob, byte Seconds)[] cells)
    {
        data[chain + 2] = (byte)cells.Length;
        data[chain + 3] = (byte)cells.Length;
        data[chain + 0x0C] = 0x80;
        data[chain + 0x0E] = 0x81;
        data[chain + 0x1C] = 0x80;
        data[chain + 0x1D] = 1;
        for (var i = 0; i < 16; i++)
        {
            data[chain + 0xA4 + (i * 4) + 1] = (byte)(i == 0 ? 16 : 235);
            data[chain + 0xA4 + (i * 4) + 2] = 128;
            data[chain + 0xA4 + (i * 4) + 3] = 128;
        }

        const int ProgramMap = 0xEC;
        const int Playback = 0xF0;
        var position = Playback + (cells.Length * 24);
        SetUInt16(data, chain + 0xE6, ProgramMap);
        SetUInt16(data, chain + 0xE8, Playback);
        SetUInt16(data, chain + 0xEA, (ushort)position);
        for (var i = 0; i < cells.Length; i++)
        {
            data[chain + ProgramMap + i] = (byte)(i + 1);
            var cell = chain + Playback + (i * 24);
            data[cell + 6] = (byte)(((cells[i].Seconds / 10) << 4) | (cells[i].Seconds % 10));
            data[cell + 7] = 0x40;
            SetUInt32(data, cell + 8, cells[i].First);
            SetUInt32(data, cell + 20, cells[i].Last);
            SetUInt16(data, chain + position + (i * 4), cells[i].Vob);
        }
    }

    private static void SetUInt16(byte[] data, int offset, ushort value)
        => BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset), value);

    private static void SetUInt32(byte[] data, int offset, uint value)
        => BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
}
