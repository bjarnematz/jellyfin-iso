using System.Text;
using SubtitleOcr.Core.Imaging;
using SubtitleOcr.Core.Subtitles;
using SubtitleOcr.Core.Tesseract;
using Xunit;

namespace SubtitleOcr.Core.Tests;

public class TesseractEngineTests
{
    [Fact]
    public void ParseTable_WordsOfSeveralPages_AreJoinedByLine()
    {
        const string Table = """
            level	page_num	block_num	par_num	line_num	word_num	left	top	width	height	conf	text
            1	1	0	0	0	0	0	0	100	50	-1	
            5	1	1	1	1	1	0	0	10	10	96	Guten
            5	1	1	1	1	2	0	0	10	10	96	Tag,
            5	1	1	1	2	1	0	0	10	10	96	Arthur.
            1	2	0	0	0	0	0	0	100	50	-1	
            5	3	1	1	1	1	0	0	10	10	96	Versteht
            5	3	1	1	1	2	0	0	10	10	96	ıhr
            5	3	1	1	1	3	0	0	10	10	96	wiır?
            """;

        Assert.Equal(["Guten Tag,\nArthur.", string.Empty, "Versteht ihr wir?"], TesseractEngine.ParseTable(Table, 3));
    }

    [Theory]
    [InlineData(0, 40, 30)]
    [InlineData(576, 40, 30)]
    [InlineData(1296, 20, 15)]
    public void ToGrayscale_LargeFrame_IsReduced(int frameHeight, int expectedWidth, int expectedHeight)
    {
        const int Border = 20;

        var bitmap = new SubBitmap(40, 30);
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width / 2; x++)
            {
                bitmap.SetPixel(x, y, 255, 255, 255, 255);
            }
        }

        var file = TesseractEngine.ToGrayscale(new SubtitleImage { Bitmap = bitmap, FrameHeight = frameHeight }, invertLuma: false);

        var width = expectedWidth + (2 * Border);
        var height = expectedHeight + (2 * Border);
        var header = $"P5\n{width} {height}\n255\n";
        Assert.Equal(header, Encoding.ASCII.GetString(file, 0, header.Length));
        Assert.Equal(header.Length + (width * height), file.Length);

        var row = file.AsSpan(header.Length + (Border * width), width);
        Assert.Equal(255, row[Border - 1]);
        Assert.Equal(0, row[Border]);
        Assert.Equal(0, row[Border + (expectedWidth / 2) - 1]);
        Assert.Equal(255, row[Border + (expectedWidth / 2)]);
    }

    [Fact]
    public async Task CreateAsync_MissingProgram_ReturnsNull()
    {
        Assert.Null(await TesseractEngine.CreateAsync("/nonexistent/tesseract", TestContext.Current.CancellationToken));
    }
}
