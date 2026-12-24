using System;
using System.Linq;
using MediaBrowser.MediaEncoding.Discs;
using Xunit;

namespace Jellyfin.MediaEncoding.Tests.Discs;

public class InterlaceDetectorTests
{
    [Theory]
    [InlineData(true, "0,0,101", "0,0,90", "2,0,80", "0,0,101", "0,0,3")]
    [InlineData(false, "0,0,101", "60,0,40", "0,0,101", "0,0,101", "0,0,101")]
    [InlineData(false, "0,0,101", "0,0,101", "0,0,0", "0,0,1", "0,0,2")]
    [InlineData(true, "26,38,37", "30,32,39", "0,0,101", "0,0,101", "0,0,101")]
    [InlineData(false, "15,0,86", "0,0,101", "0,0,101", "0,0,101", "0,0,101")]
    [InlineData(false)]
    public void IsProgressive_ReturnsExpected(bool expected, params string[] samples)
    {
        var output = string.Concat(samples.Select(s => s.Split(',')).Select(s =>
            "[Parsed_idet_0 @ 0x1] Single frame detection: TFF:    99 BFF:     0 Progressive:     0 Undetermined:     0\n"
            + $"[Parsed_idet_0 @ 0x1] Multi frame detection: TFF: {s[0],5} BFF: {s[1],5} Progressive: {s[2],5} Undetermined:     0\n"));

        Assert.Equal(expected, InterlaceDetector.IsProgressive(output));
    }

    [Fact]
    public void GetArguments_SpreadsSamples()
    {
        var arguments = InterlaceDetector.GetArguments("-f concat -i file:\"a\"", TimeSpan.FromSeconds(100));

        Assert.StartsWith("-hide_banner -nostats -ss 10.000 -f concat -i file:\"a\" -ss 30.000 ", arguments, StringComparison.Ordinal);
        Assert.EndsWith("-map 4:v:0 -vf idet -frames:v 100 -f null -", arguments, StringComparison.Ordinal);
    }
}
