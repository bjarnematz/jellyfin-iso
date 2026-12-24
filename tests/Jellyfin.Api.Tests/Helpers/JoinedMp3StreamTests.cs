using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Jellyfin.Api.Helpers.AudioBooks;
using Xunit;

namespace Jellyfin.Api.Tests.Helpers;

public sealed class JoinedMp3StreamTests : IDisposable
{
    private const int FrameLength = 417; // MPEG 1 layer III, 128 kbit/s, 44.1 kHz

    private readonly string _folder = Directory.CreateTempSubdirectory("jellyfin-test-").FullName;

    public void Dispose()
        => Directory.Delete(_folder, true);

    [Fact]
    public async Task Read_TagsAndInfoFrames_OnlyAudioOfLaterFiles()
    {
        var first = CreateFile("1.mp3", 'a', 10);
        var second = CreateFile("2.mp3", 'b', 30);
        await using var stream = new JoinedMp3Stream([first, second], [TimeSpan.TicksPerSecond, TimeSpan.TicksPerSecond * 3]);
        using var target = new MemoryStream();
        await stream.CopyToAsync(target, TestContext.Current.CancellationToken);
        var data = target.ToArray();

        Assert.Equal(stream.Length, data.Length);
        Assert.Equal("ID3", Encoding.ASCII.GetString(data, 0, 3));
        Assert.Equal(10, data.Count(i => i == 'a') / (FrameLength - 4));
        Assert.Equal(30, data.Count(i => i == 'b') / (FrameLength - 4));
        Assert.Equal(-1, data.AsSpan().IndexOf("TAG"u8));

        var info = data.AsSpan(data.AsSpan().IndexOf("Xing"u8));
        Assert.Equal(4 * 44100 / 1152, (int)BinaryPrimitives.ReadUInt32BigEndian(info[8..]));
        Assert.Equal(-1, info[4..].IndexOf("Xing"u8));

        // The second file starts after a quarter of the time and of the data
        Assert.InRange(info[16 + 25], 63, 67);
    }

    [Fact]
    public void Seek_SameDataAsReadingFromStart()
    {
        using var stream = new JoinedMp3Stream([CreateFile("1.mp3", 'a', 10), CreateFile("2.mp3", 'b', 10)], []);
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        var buffer = new byte[1000];
        for (var position = 0L; position < stream.Length - buffer.Length; position += 777)
        {
            stream.Position = position;
            stream.ReadExactly(buffer);
            Assert.True(data.AsSpan((int)position, buffer.Length).SequenceEqual(buffer));
        }

        stream.Position = stream.Length;
        Assert.Equal(0, stream.Read(buffer));
    }

    private string CreateFile(string name, char content, int frames)
    {
        using var file = new MemoryStream();
        file.Write("ID3\u0004\0\0\0\0\0\u0010"u8);
        file.Write(new byte[16]);

        var info = CreateFrame('\0');
        "Xing"u8.CopyTo(info.AsSpan(36));
        file.Write(info);
        for (var i = 0; i < frames; i++)
        {
            file.Write(CreateFrame(content));
        }

        var tag = new byte[128];
        "TAG"u8.CopyTo(tag);
        file.Write(tag);

        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, file.ToArray());
        return path;
    }

    private static byte[] CreateFrame(char content)
    {
        var frame = new byte[FrameLength];
        Array.Fill(frame, (byte)content);
        byte[] header = [0xFF, 0xFB, 0x90, 0x00];
        header.CopyTo(frame, 0);
        return frame;
    }
}
