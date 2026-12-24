using System;
using System.Collections.Generic;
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
    // Two long titles are rather versions of a movie, especially if they have the same length
    private static readonly TimeSpan _maxEpisodeLength = TimeSpan.FromMinutes(100);
    private static readonly TimeSpan _minMovieLength = TimeSpan.FromMinutes(60);
    private static readonly TimeSpan _versionLengthTolerance = TimeSpan.FromSeconds(10);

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
                GetEpisodes(titles, main),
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

    /// <summary>
    /// Selects the titles which are episodes if the disc belongs to a series.
    /// </summary>
    /// <param name="titles">All titles of the disc.</param>
    /// <param name="main">The main title.</param>
    /// <returns>The episodes, only the main title for a movie with several versions.</returns>
    internal static IReadOnlyList<DiscEpisode> GetEpisodes(IReadOnlyList<DiscTitle> titles, DiscTitle main)
    {
        var episodes = DiscEpisodeFinder.SelectEpisodes(titles);
        if (episodes.Count < 2)
        {
            return episodes;
        }

        var lengths = episodes.Select(e => titles.First(t => t.Number == e.TitleNumber).Duration / e.EpisodeCount).ToList();
        var isMovie = lengths.Min() >= _maxEpisodeLength
            || (lengths.Min() >= _minMovieLength && lengths.Max() - lengths.Min() <= _versionLengthTolerance);
        return isMovie ? [new DiscEpisode(main.Number, 1)] : episodes;
    }

    private static string[] GetLanguages(DiscTitle title, bool isAudio)
        => title.Streams
            .Where(s => s.IsAudio == isAudio)
            .Select(s => s.Language)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();
}
