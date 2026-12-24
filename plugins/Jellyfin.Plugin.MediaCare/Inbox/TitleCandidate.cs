using System;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// A movie or series which could be on a disc.
/// </summary>
/// <param name="TmdbId">The id at TMDb.</param>
/// <param name="Name">The name in the language of the library.</param>
/// <param name="OriginalName">The original name.</param>
/// <param name="Year">The year of the release.</param>
/// <param name="RunTime">The run time of a movie.</param>
/// <param name="ImageUrl">The URL of the poster.</param>
public record TitleCandidate(int TmdbId, string Name, string? OriginalName, int? Year, TimeSpan? RunTime, string? ImageUrl)
{
    /// <summary>
    /// Gets a value indicating whether the run time fits to the disc.
    /// </summary>
    public bool IsRunTimeMatch { get; init; }

    /// <summary>
    /// Gets a value indicating whether name and run time leave no doubt.
    /// </summary>
    public bool IsCertain { get; init; }
}
