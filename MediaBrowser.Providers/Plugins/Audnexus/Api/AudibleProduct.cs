using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MediaBrowser.Providers.Plugins.Audnexus.Api;

/// <summary>
/// An audiobook in the Audible catalog.
/// </summary>
/// <param name="Asin">The Audible id.</param>
/// <param name="Title">The title.</param>
/// <param name="Subtitle">The subtitle.</param>
/// <param name="Authors">The authors.</param>
/// <param name="Series">The series.</param>
/// <param name="RuntimeMinutes">The duration in minutes.</param>
/// <param name="ReleaseDate">The release date.</param>
/// <param name="Images">The addresses of the cover by size.</param>
public sealed record AudibleProduct(
    string Asin,
    string? Title,
    string? Subtitle,
    IReadOnlyList<AudnexusName>? Authors,
    IReadOnlyList<AudibleSeries>? Series,
    [property: JsonPropertyName("runtime_length_min")] int? RuntimeMinutes,
    [property: JsonPropertyName("release_date")] string? ReleaseDate,
    [property: JsonPropertyName("product_images")] IReadOnlyDictionary<string, string>? Images);
