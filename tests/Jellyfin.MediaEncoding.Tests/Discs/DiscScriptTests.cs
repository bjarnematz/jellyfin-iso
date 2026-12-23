using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.MediaEncoding.Discs;
using MediaBrowser.MediaEncoding.Probing;
using Xunit;

namespace Jellyfin.MediaEncoding.Tests.Discs;

public class DiscScriptTests
{
    private const long Gibibyte = 1024 * 1024 * 1024;

    [Fact]
    public void GetRanges_LargeRange_IsSplit()
        => Assert.Equal(
            [
                "subfile,,start,2048,end,1073743872,,:file:/a.iso",
                "subfile,,start,1073743872,end,2147485696,,:file:/a.iso",
                "subfile,,start,2147485696,end,2147487744,,:file:/a.iso"
            ],
            DiscScript.GetRanges([("/a.iso", 4 * Gibibyte)], 2048, (2 * Gibibyte) + 2048));

    [Fact]
    public void GetRanges_SeveralFiles_UsesOffsetsOfEachFile()
        => Assert.Equal(
            [
                "subfile,,start,600,end,1000,,:file:/2.vob",
                "subfile,,start,0,end,100,,:file:/3.vob"
            ],
            DiscScript.GetRanges([("/1.vob", 1000), ("/2.vob", 1000), ("/3.vob", 1000)], 1600, 500));

    [Fact]
    public void Apply_TracksInDifferentOrder_PrefersFirstOfPlaylist()
    {
        // The audio description has the lowest id, but comes last in the playlist
        var title = new DiscTitle(
            2,
            [new DiscSegment(["/1.m2ts"], 0, 1000, TimeSpan.FromSeconds(10)) { IsWholeFile = true }],
            [
                new DiscStream(0x1011, null, null),
                new DiscStream(0x1100, null, "eng"),
                new DiscStream(0x1104, null, "deu"),
                new DiscStream(0x1103, null, "deu"),
                new DiscStream(0x1101, null, "deu")
            ],
            []);
        var result = new InternalMediaInfoResult
        {
            Streams =
            [
                new MediaStreamInfo { CodecType = CodecType.Video, Id = "0x1011" },
                new MediaStreamInfo { CodecType = CodecType.Audio, Channels = 8, Id = "0x1100" },
                new MediaStreamInfo { CodecType = CodecType.Audio, Channels = 2, Id = "0x1101" },
                new MediaStreamInfo { CodecType = CodecType.Audio, Channels = 6, Id = "0x1103" },
                new MediaStreamInfo { CodecType = CodecType.Audio, Channels = 8, Id = "0x1104" },
                new MediaStreamInfo { CodecType = CodecType.Audio, Channels = 6, Id = "0x1104" },
                new MediaStreamInfo { CodecType = CodecType.Audio, Channels = 0, Id = "0x1fff" }
            ]
        };

        DiscScript.Apply(title, result);

        Assert.Equal([null, "eng", "deu", "deu", "deu", "deu"], result.Streams.Select(s => s.Tags!.GetValueOrDefault("language")));
        Assert.Equal([1, 4], result.Streams.Select((s, i) => (s, i)).Where(s => s.s.Disposition?.GetValueOrDefault("default") == 1).Select(s => s.i));
    }
}
