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
            if (titles.Count == 0)
            {
                titles = BlurayReader.ReadTitles(path);
                main = BlurayReader.SelectMainTitle(titles);
            }

            var extras = SelectExtras(titles, main);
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
    /// <returns>The bonus features in the order of the disc.</returns>
    internal static IReadOnlyList<DiscExtra> SelectExtras(IReadOnlyList<DiscTitle> titles, DiscTitle? mainTitle)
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
            if (!unique.Exists(u => u.IsSameAs(content)))
            {
                unique.Add(content);
            }
        }

        return unique
            .Where(c => c.Duration >= _minExtraLength && c.Title.Streams.Any(s => s.IsAudio) && !c.IsPlayAll(unique))
            .OrderBy(c => c.Title.Number)
            .Select(c => new DiscExtra(c.Title.Number, c.Duration))
            .ToList();

        bool IsMenu(DiscTitleContent content)
            => content.Parts.Where(p => looped.Contains((p.File, p.Start))).Sum(p => p.Duration.TotalSeconds) > content.Duration.TotalSeconds / 2;
    }
}
