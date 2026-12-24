using System;
using System.Collections.Generic;

namespace MediaBrowser.Controller.MediaEncoding;

/// <summary>
/// The content of a disc.
/// </summary>
/// <param name="IsBluray">Whether the disc is a Blu-ray instead of a DVD.</param>
/// <param name="Name">The name which the disc gives itself, if any.</param>
/// <param name="Duration">The run time of the main title.</param>
/// <param name="Episodes">The titles which are episodes if the disc belongs to a series. A movie has only one.</param>
/// <param name="AudioLanguages">The ISO 639-2 codes of the audio tracks of the main title.</param>
/// <param name="SubtitleLanguages">The ISO 639-2 codes of the subtitles of the main title.</param>
/// <param name="MissingBytes">How much of the data which the disc announces isn't there, for example during a copy.</param>
public record DiscDescription(
    bool IsBluray,
    string? Name,
    TimeSpan Duration,
    IReadOnlyList<DiscEpisode> Episodes,
    IReadOnlyList<string> AudioLanguages,
    IReadOnlyList<string> SubtitleLanguages,
    long MissingBytes);
