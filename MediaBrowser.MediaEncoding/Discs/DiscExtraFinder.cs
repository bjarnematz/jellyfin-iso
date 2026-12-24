using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;

namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// Finds the bonus features of a movie on a disc.
/// </summary>
/// <remarks>
/// Discs don't tell what their titles are. Everything next to the main feature is a bonus feature, unless it is
/// another version of the feature, a menu, or a notice. Menus loop or stop at their last picture, notices are short
/// or silent.
/// </remarks>
public class DiscExtraFinder : IDiscExtraFinder
{
    // Logos and notices are shorter
    private static readonly TimeSpan _minExtraLength = TimeSpan.FromSeconds(45);

    // DVDs show their notices in several languages and their logos one after another in a single title,
    // but unlike scenes and trailers, these have no audio language
    private static readonly TimeSpan _minDvdExtraLength = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan _minDvdExtraLengthWithoutLanguage = TimeSpan.FromSeconds(60);

    // Copies can lack the black pictures at the end
    private static readonly TimeSpan _copyLengthTolerance = TimeSpan.FromSeconds(1);

    private readonly ILogger<DiscExtraFinder> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscExtraFinder"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public DiscExtraFinder(ILogger<DiscExtraFinder> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public IReadOnlyList<DiscExtra> GetExtras(string path)
    {
        try
        {
            var titles = DvdReader.ReadTitles(path);
            var main = DvdReader.SelectMainTitle(titles);
            var isDvd = titles.Count > 0;
            if (!isDvd)
            {
                titles = BlurayReader.ReadTitles(path);
                main = BlurayReader.SelectMainTitle(titles);
            }

            var extras = SelectExtras(titles, main, isDvd);
            _logger.LogDebug("Found {Count} bonus features in {TitleCount} titles of disc {Path}", extras.Count, titles.Count, path);
            return extras;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentOutOfRangeException)
        {
            _logger.LogError(ex, "Error reading disc {Path}", path);
            return [];
        }
    }

    /// <summary>
    /// Selects the titles which are bonus features.
    /// </summary>
    /// <param name="titles">All titles of the disc.</param>
    /// <param name="mainTitle">The main feature.</param>
    /// <param name="isDvd">Whether the disc is a DVD.</param>
    /// <returns>The bonus features in the order of the disc.</returns>
    internal static IReadOnlyList<DiscExtra> SelectExtras(IReadOnlyList<DiscTitle> titles, DiscTitle? mainTitle, bool isDvd)
    {
        if (mainTitle is null)
        {
            return [];
        }

        var main = new DiscTitleContent(mainTitle);
        var contents = titles.Select(t => new DiscTitleContent(t)).ToList();

        // Some discs also list the video of a menu once without the loop
        var looped = contents
            .Where(c => BlurayReader.IsLoop(c.Title))
            .SelectMany(c => c.Parts)
            .Select(p => (p.File, p.Start))
            .ToHashSet();

        // The same video can have several titles, for example one for each menu language
        var unique = new List<DiscTitleContent>();
        foreach (var content in contents
            .Where(c => c.Parts.Count > 0 && !c.Title.HasEndlessStill && !IsMenu(c) && !c.Overlaps(main))
            .OrderByDescending(c => c.Languages.Count)
            .ThenByDescending(c => c.Title.Streams.Count)
            .ThenBy(c => c.Title.Number))
        {
            if (!unique.Exists(u => u.IsSameAs(content) || IsCopy(u.Title, content.Title)))
            {
                unique.Add(content);
            }
        }

        return unique
            .Where(c => c.Duration >= GetMinLength(c.Title) && c.Title.Streams.Any(s => s.IsAudio) && !c.IsPlayAll(unique))
            .OrderBy(c => c.Title.Number)
            .Select(c => new DiscExtra(c.Title.Number, c.Duration))
            .ToList();

        TimeSpan GetMinLength(DiscTitle title)
            => !isDvd ? _minExtraLength
                : title.Streams.Any(s => s.IsAudio && s.Language is not null) ? _minDvdExtraLength
                : _minDvdExtraLengthWithoutLanguage;

        bool IsMenu(DiscTitleContent content)
            => content.Parts.Where(p => looped.Contains((p.File, p.Start))).Sum(p => p.Duration.TotalSeconds) > content.Duration.TotalSeconds / 2;
    }

    // Some discs store the same trailer twice
    private static bool IsCopy(DiscTitle title, DiscTitle other)
        => (title.Duration - other.Duration).Duration() <= _copyLengthTolerance
            && Math.Abs(title.Size - other.Size) <= title.Size * 0.005;
}
