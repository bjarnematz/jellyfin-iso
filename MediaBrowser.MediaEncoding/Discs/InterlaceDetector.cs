using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// Finds out whether video which is stored as interlaced really shows two different moments per frame.
/// </summary>
/// <remarks>
/// Movies on discs are often stored as interlaced although every frame is a complete picture.
/// Deinterlacing them would only cost time and sharpness.
/// </remarks>
internal static partial class InterlaceDetector
{
    private const int SampleCount = 5;
    private const int FramesPerSample = 100;
    private const int MinDeterminedFrames = 20;
    private const double MaxInterlacedShare = 0.1;

    [GeneratedRegex(@"Multi frame detection:\s*TFF:\s*(?<tff>\d+)\s*BFF:\s*(?<bff>\d+)\s*Progressive:\s*(?<progressive>\d+)")]
    private static partial Regex ResultRegex();

    /// <summary>
    /// Gets the FFmpeg arguments to analyze samples from the whole title.
    /// </summary>
    /// <param name="input">The input options and the input.</param>
    /// <param name="duration">The run time of the title.</param>
    /// <returns>The arguments.</returns>
    public static string GetArguments(string input, TimeSpan duration)
    {
        var inputs = new StringBuilder("-hide_banner -nostats");
        var outputs = new StringBuilder();
        for (var i = 0; i < SampleCount; i++)
        {
            var position = duration.TotalSeconds * (i + 0.5) / SampleCount;
            inputs.Append(CultureInfo.InvariantCulture, $" -ss {position:F3} {input}");
            outputs.Append(CultureInfo.InvariantCulture, $" -map {i}:v:0 -vf idet -frames:v {FramesPerSample} -f null -");
        }

        return inputs.Append(outputs).ToString();
    }

    /// <summary>
    /// Evaluates the output of FFmpeg.
    /// </summary>
    /// <param name="output">The log of FFmpeg.</param>
    /// <returns><c>true</c> if all samples consist of complete pictures, <c>false</c> if not or if it is unclear.</returns>
    public static bool IsProgressive(string output)
    {
        var samples = ResultRegex().Matches(output)
            .Select(m => (Top: GetCount(m, "tff"), Bottom: GetCount(m, "bff"), Progressive: GetCount(m, "progressive")))
            .Where(c => c.Top + c.Bottom + c.Progressive >= MinDeterminedFrames)
            .ToList();

        // Black or still pictures can't be judged, so a few samples may be missing
        return samples.Count > SampleCount / 2 && !samples.Exists(s => IsInterlaced(s.Top, s.Bottom, s.Progressive));
    }

    // Interlaced video always shows the same field first, while noise and grain look like a random order.
    // The difference has to be larger than what chance explains.
    private static bool IsInterlaced(int top, int bottom, int progressive)
    {
        var difference = Math.Abs(top - bottom);
        return difference > (top + bottom + progressive) * MaxInterlacedShare
            && difference > 3 * Math.Sqrt(top + bottom);
    }

    private static int GetCount(Match match, string group)
        => int.Parse(match.Groups[group].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
}
