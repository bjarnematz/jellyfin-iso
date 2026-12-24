using System.Collections.Generic;

namespace MediaBrowser.Providers.Books.Audiobookshelf;

/// <summary>
/// The content of a metadata.json file of Audiobookshelf.
/// </summary>
/// <param name="Metadata">The same data in files of older versions.</param>
/// <param name="Title">The title.</param>
/// <param name="Subtitle">The subtitle.</param>
/// <param name="Authors">The authors.</param>
/// <param name="Narrators">The narrators.</param>
/// <param name="Series">The series with the number of the book, such as "TKKG #1".</param>
/// <param name="Genres">The genres.</param>
/// <param name="Tags">The tags.</param>
/// <param name="PublishedYear">The year.</param>
/// <param name="Publisher">The publisher.</param>
/// <param name="Description">The description.</param>
/// <param name="Isbn">The ISBN.</param>
/// <param name="Asin">The Audible id.</param>
public sealed record AudiobookshelfMetadata(
    AudiobookshelfMetadata? Metadata,
    string? Title,
    string? Subtitle,
    IReadOnlyList<string>? Authors,
    IReadOnlyList<string>? Narrators,
    IReadOnlyList<string>? Series,
    IReadOnlyList<string>? Genres,
    IReadOnlyList<string>? Tags,
    string? PublishedYear,
    string? Publisher,
    string? Description,
    string? Isbn,
    string? Asin);
