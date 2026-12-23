using MediaBrowser.MediaEncoding.Discs;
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
}
