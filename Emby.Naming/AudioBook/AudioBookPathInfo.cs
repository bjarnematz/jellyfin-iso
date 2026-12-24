namespace Emby.Naming.AudioBook;

/// <summary>
/// What the folder and file names say about an audiobook.
/// </summary>
/// <param name="Title">The title without number, year and narrator.</param>
/// <param name="SeriesName">The name of the series, if there is one.</param>
/// <param name="SeriesIndex">The number within the series.</param>
/// <param name="Year">The year of publication.</param>
/// <param name="Author">The author.</param>
/// <param name="Narrator">The narrator.</param>
public record AudioBookPathInfo(
    string Title,
    string? SeriesName = null,
    int? SeriesIndex = null,
    int? Year = null,
    string? Author = null,
    string? Narrator = null);
