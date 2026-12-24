using System;
using System.IO;
using System.Linq;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// Tells what is on a disc.
/// </summary>
public class DiscInspector : IDiscInspector
{
    private readonly ILogger<DiscInspector> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscInspector"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public DiscInspector(ILogger<DiscInspector> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public DiscDescription? Inspect(string path)
    {
        try
        {
            var titles = DvdReader.ReadTitles(path);
            var main = DvdReader.SelectMainTitle(titles);
            var isBluray = main is null;
            if (isBluray)
            {
                titles = BlurayReader.ReadTitles(path);
                main = BlurayReader.SelectMainTitle(titles);
            }

            if (main is null)
            {
                return null;
            }

            return new DiscDescription(
                isBluray,
                isBluray ? BlurayReader.ReadName(path) : DvdReader.ReadName(path),
                main.Duration,
                DiscEpisodeFinder.SelectEpisodes(titles),
                GetLanguages(main, true),
                GetLanguages(main, false),
                isBluray ? BlurayReader.GetMissingBytes(path) : DvdReader.GetMissingBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentOutOfRangeException)
        {
            _logger.LogError(ex, "Error reading disc {Path}", path);
            return null;
        }
    }

    private static string[] GetLanguages(DiscTitle title, bool isAudio)
        => title.Streams
            .Where(s => s.IsAudio == isAudio)
            .Select(s => s.Language)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();
}
