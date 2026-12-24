using System;
using System.Collections.Generic;

namespace MediaBrowser.Providers.Plugins.Audnexus.Api;

/// <summary>
/// An audiobook, as described by Audnexus.
/// </summary>
/// <param name="Asin">The Audible id.</param>
/// <param name="Title">The title.</param>
/// <param name="Subtitle">The subtitle.</param>
/// <param name="Authors">The authors.</param>
/// <param name="Narrators">The narrators.</param>
/// <param name="Summary">The description with HTML tags.</param>
/// <param name="Description">The short description.</param>
/// <param name="Genres">The genres and tags.</param>
/// <param name="Image">The address of the cover.</param>
/// <param name="PublisherName">The publisher.</param>
/// <param name="ReleaseDate">The release date.</param>
/// <param name="RuntimeLengthMin">The duration in minutes.</param>
/// <param name="SeriesPrimary">The series.</param>
/// <param name="Rating">The rating between 0 and 5.</param>
public sealed record AudnexusBook(
    string Asin,
    string Title,
    string? Subtitle,
    IReadOnlyList<AudnexusName>? Authors,
    IReadOnlyList<AudnexusName>? Narrators,
    string? Summary,
    string? Description,
    IReadOnlyList<AudnexusGenre>? Genres,
    string? Image,
    string? PublisherName,
    DateTime? ReleaseDate,
    double? RuntimeLengthMin,
    AudnexusSeries? SeriesPrimary,
    string? Rating);
