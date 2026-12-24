using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;

namespace Emby.Server.Implementations.Library;

/// <summary>
/// Creates an extra for every bonus feature on the discs of a video.
/// </summary>
public class DiscExtraResolver
{
    private readonly IDiscExtraFinder _discExtraFinder;
    private readonly ILocalizationManager _localization;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscExtraResolver"/> class.
    /// </summary>
    /// <param name="discExtraFinder">The disc extra finder.</param>
    /// <param name="localization">The localization manager.</param>
    public DiscExtraResolver(IDiscExtraFinder discExtraFinder, ILocalizationManager localization)
    {
        _discExtraFinder = discExtraFinder;
        _localization = localization;
    }

    /// <summary>
    /// Resolves the bonus features of a video.
    /// </summary>
    /// <param name="owner">The video.</param>
    /// <returns>The extras, empty if the video isn't a disc.</returns>
    public IReadOnlyList<Video> Resolve(Video owner)
    {
        var extras = new List<Video>();
        if (DiscTitlePath.IsDiscTitle(owner.Path))
        {
            return extras;
        }

        AddExtras(owner.Path, owner.VideoType);

        // Other parts and versions are only known by their path. Folders are always videos of their own.
        foreach (var path in owner.AdditionalParts.Concat(owner.LocalAlternateVersions).Where(IsImage))
        {
            AddExtras(path, VideoType.Iso);
        }

        return extras;

        void AddExtras(string path, VideoType videoType)
        {
            if (videoType is not (VideoType.Iso or VideoType.Dvd or VideoType.BluRay))
            {
                return;
            }

            foreach (var extra in _discExtraFinder.GetExtras(path))
            {
                extras.Add(new Video
                {
                    Path = DiscTitlePath.Create(path, videoType != VideoType.Iso, extra.TitleNumber),
                    Name = GetName(extras.Count + 1, extra.Duration),
                    VideoType = videoType,
                    IsoType = videoType == VideoType.Iso ? IsoType.Dvd : null,
                    ExtraType = ExtraType.Unknown,
                    IsInMixedFolder = true
                });
            }
        }
    }

    private static bool IsImage(string path)
        => Path.GetExtension(path.AsSpan()) is var extension
            && (extension.Equals(".iso", StringComparison.OrdinalIgnoreCase) || extension.Equals(".img", StringComparison.OrdinalIgnoreCase));

    // Discs don't name their bonus features, so the run time is the best hint to what they are
    private string GetName(int number, TimeSpan duration)
    {
        var name = string.Format(
            CultureInfo.InvariantCulture,
            _localization.GetServerLocalizedString("NameExtraNumbered"),
            _localization.GetServerLocalizedString("NameExtraUnknown"),
            number);
        return string.Create(CultureInfo.InvariantCulture, $"{name} ({Math.Max(1, Math.Round(duration.TotalMinutes)):0} min)");
    }
}
