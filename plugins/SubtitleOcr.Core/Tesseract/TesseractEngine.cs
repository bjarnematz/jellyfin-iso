using System.Diagnostics;
using System.Globalization;
using System.Text;
using SubtitleOcr.Core.Subtitles;

namespace SubtitleOcr.Core.Tesseract;

/// <summary>
/// Reads subtitle images with an installed Tesseract. Its network knows the language, so it copes with fonts and
/// italics for which the glyph database has no samples.
/// </summary>
public sealed class TesseractEngine
{
    // Letters as large as on a Blu-ray are misread more often, 9 lines out of 350 instead of 2 at this size
    private const int PreferredFrameHeight = 648;
    private const int Border = 20;

    private readonly string _path;

    private TesseractEngine(string path, IReadOnlySet<string> languages)
    {
        _path = path;
        Languages = languages;
    }

    /// <summary>The installed languages, as ISO 639-2/T codes.</summary>
    public IReadOnlySet<string> Languages { get; }

    /// <summary>Finds out whether Tesseract is installed and which languages it knows.</summary>
    /// <returns>The engine, or null if it cannot be started.</returns>
    public static async Task<TesseractEngine?> CreateAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var output = await RunAsync(path, ["--list-langs"], cancellationToken).ConfigureAwait(false);
            return new TesseractEngine(path, output.Split('\n').Select(l => l.Trim()).Where(l => l.Length == 3).ToHashSet(StringComparer.Ordinal));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Reads images in one run, since loading the network takes longer than reading a few lines.</summary>
    /// <param name="images">The images.</param>
    /// <param name="invertLuma">Whether the text is dark instead of light.</param>
    /// <param name="language">The language, one of <see cref="Languages"/>.</param>
    /// <param name="tempFolder">The folder for the images while they are read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The text of each image, empty where none was found.</returns>
    public async Task<IReadOnlyList<string>> RecognizeAsync(
        IReadOnlyList<SubtitleImage> images, bool invertLuma, string language, string tempFolder, CancellationToken cancellationToken)
    {
        if (images.Count == 0)
        {
            return [];
        }

        var folder = Directory.CreateDirectory(Path.Combine(tempFolder, "subtitleocr-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var list = new StringBuilder();
            for (var i = 0; i < images.Count; i++)
            {
                var file = Path.Combine(folder, i.ToString(CultureInfo.InvariantCulture) + ".pgm");
                await File.WriteAllBytesAsync(file, ToGrayscale(images[i], invertLuma), cancellationToken).ConfigureAwait(false);
                list.Append(file).Append('\n');
            }

            var listFile = Path.Combine(folder, "list.txt");
            await File.WriteAllTextAsync(listFile, list.ToString(), cancellationToken).ConfigureAwait(false);

            // Mode 6 expects a single block of text. The table names the page of every word, while plain text
            // would leave out pages without any.
            var output = await RunAsync(_path, [listFile, "stdout", "-l", language, "--psm", "6", "tsv"], cancellationToken).ConfigureAwait(false);
            return ParseTable(output, images.Count);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Puts the words of the table together.</summary>
    /// <param name="table">Columns: level, page, block, paragraph, line, word, left, top, width, height, confidence, text.</param>
    /// <param name="pageCount">The number of pages.</param>
    /// <returns>The text of each page.</returns>
    internal static IReadOnlyList<string> ParseTable(string table, int pageCount)
    {
        const string WordLevel = "5";

        var pages = Enumerable.Range(0, pageCount).Select(_ => new StringBuilder()).ToList();
        (int Page, string Line) previous = (-1, string.Empty);
        foreach (var row in table.Split('\n'))
        {
            var columns = row.TrimEnd('\r').Split('\t', 12);
            if (columns.Length < 12
                || columns[0] != WordLevel
                || string.IsNullOrWhiteSpace(columns[11])
                || !int.TryParse(columns[1], NumberStyles.None, CultureInfo.InvariantCulture, out var page)
                || page < 1
                || page > pageCount)
            {
                continue;
            }

            var current = (Page: page, Line: string.Join('.', columns[2], columns[3], columns[4]));
            var text = pages[page - 1];
            if (text.Length > 0)
            {
                text.Append(current == previous ? ' ' : '\n');
            }

            // The letter ı only exists in Turkish and is a misread i everywhere else, or half of one
            text.Append(columns[11].Trim().Replace("iı", "i", StringComparison.Ordinal).Replace('ı', 'i'));
            previous = current;
        }

        return pages.ConvertAll(p => p.ToString());
    }

    /// <summary>Dark text on white, keeping the smooth edges which a mask would lose. The outline of the letters
    /// disappears, since it is as dark as the background is meant to be bright.</summary>
    /// <returns>The image as PGM file.</returns>
    internal static byte[] ToGrayscale(SubtitleImage image, bool invertLuma)
    {
        var bitmap = image.Bitmap;
        var ink = new byte[bitmap.Width * bitmap.Height];
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var (r, g, b, a) = bitmap.GetPixel(x, y);
                var luma = ((299 * r) + (587 * g) + (114 * b)) / 1000;
                ink[(y * bitmap.Width) + x] = (byte)((invertLuma ? 255 - luma : luma) * a / 255);
            }
        }

        var step = Math.Max(1, (double)image.FrameHeight / PreferredFrameHeight);
        var scaledWidth = (int)Math.Ceiling(bitmap.Width / step);
        var scaledHeight = (int)Math.Ceiling(bitmap.Height / step);
        var width = scaledWidth + (2 * Border);
        var height = scaledHeight + (2 * Border);
        var header = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"P5\n{width} {height}\n255\n"));
        var data = new byte[header.Length + (width * height)];
        header.CopyTo(data, 0);
        Array.Fill(data, (byte)255, header.Length, width * height);

        for (var y = 0; y < scaledHeight; y++)
        {
            for (var x = 0; x < scaledWidth; x++)
            {
                data[header.Length + ((y + Border) * width) + x + Border] = (byte)(255 - GetAverage(x * step, y * step));
            }
        }

        return data;

        // The mean of all pixels below the new pixel, weighted by how much of them it covers
        double GetAverage(double left, double top)
        {
            var sum = 0d;
            for (var y = (int)top; y < Math.Min(top + step, bitmap.Height); y++)
            {
                var rowWeight = Math.Min(y + 1, top + step) - Math.Max(y, top);
                for (var x = (int)left; x < Math.Min(left + step, bitmap.Width); x++)
                {
                    sum += ink[(y * bitmap.Width) + x] * rowWeight * (Math.Min(x + 1, left + step) - Math.Max(x, left));
                }
            }

            return sum / (step * step);
        }
    }

    private static async Task<string> RunAsync(string path, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(path, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        // The caller runs several at once, its own threads would only get in their way
        startInfo.Environment["OMP_THREAD_LIMIT"] = "1";

        using var process = new Process { StartInfo = startInfo };
        process.Start();
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"Tesseract exited {process.ExitCode}: {(await stderr.ConfigureAwait(false)).Trim()}");
            }

            return await stdout.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }
}
