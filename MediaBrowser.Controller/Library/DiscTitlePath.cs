using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;

namespace MediaBrowser.Controller.Library;

/// <summary>
/// Builds and reads the paths of items which are a single title of a disc.
/// </summary>
/// <remarks>
/// Every item needs its own path, but the titles of a disc share one image or folder. The title number is therefore
/// added to the name: <c>/tv/Disc 1.iso</c> becomes <c>/tv/Disc 1#title=3.iso</c>, and the folder <c>/tv/Disc 1</c>
/// becomes <c>/tv/Disc 1#title=3.disc</c>. No file exists at such a path, but metadata files can be stored next to it.
/// </remarks>
public static class DiscTitlePath
{
    private const string Marker = "#title=";
    private const string FolderExtension = ".disc";

    /// <summary>
    /// Creates the path for a title.
    /// </summary>
    /// <param name="discPath">The path of the image or folder.</param>
    /// <param name="isFolder">Whether the disc is a folder.</param>
    /// <param name="titleNumber">The DVD title number or the Blu-ray playlist number.</param>
    /// <returns>The path for the title.</returns>
    public static string Create(string discPath, bool isFolder, int titleNumber)
    {
        ArgumentException.ThrowIfNullOrEmpty(discPath);

        var extension = isFolder ? string.Empty : Path.GetExtension(discPath);
        var name = discPath[..^extension.Length];
        return string.Create(CultureInfo.InvariantCulture, $"{name}{Marker}{titleNumber}{(isFolder ? FolderExtension : extension)}");
    }

    /// <summary>
    /// Splits the path of a title.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="discPath">The path of the image or folder.</param>
    /// <param name="titleNumber">The DVD title number or the Blu-ray playlist number.</param>
    /// <returns><c>true</c> if the path belongs to a title of a disc.</returns>
    public static bool TryParse(string? path, [NotNullWhen(true)] out string? discPath, out int titleNumber)
    {
        discPath = null;
        titleNumber = 0;

        var marker = path?.LastIndexOf(Marker, StringComparison.Ordinal) ?? -1;
        if (marker <= 0)
        {
            return false;
        }

        var suffix = path.AsSpan(marker + Marker.Length);
        var extension = Path.GetExtension(suffix);
        if (extension.IsEmpty
            || !int.TryParse(suffix[..^extension.Length], NumberStyles.None, CultureInfo.InvariantCulture, out titleNumber))
        {
            return false;
        }

        discPath = extension.Equals(FolderExtension, StringComparison.Ordinal)
            ? path![..marker]
            : string.Concat(path.AsSpan(0, marker), extension);
        return true;
    }

    /// <summary>
    /// Gets a value indicating whether a path belongs to a title of a disc.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns><c>true</c> if the path belongs to a title of a disc.</returns>
    public static bool IsDiscTitle(string? path)
        => TryParse(path, out _, out _);

    /// <summary>
    /// Gets the path which exists in the file system.
    /// </summary>
    /// <param name="path">The path of an item.</param>
    /// <returns>The path of the disc for titles of a disc, otherwise the unchanged path.</returns>
    [return: NotNullIfNotNull(nameof(path))]
    public static string? GetPhysicalPath(string? path)
        => TryParse(path, out var discPath, out _) ? discPath : path;
}
