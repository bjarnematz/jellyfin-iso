using System.ComponentModel.DataAnnotations;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// What the user has confirmed for a disc.
/// </summary>
public class MoveRequest
{
    /// <summary>
    /// Gets or sets the path to the disc in the inbox.
    /// </summary>
    [Required]
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the folder of the library.
    /// </summary>
    [Required]
    public string LibraryFolder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the disc belongs to a series.
    /// </summary>
    public bool IsSeries { get; set; }

    /// <summary>
    /// Gets or sets the name of the movie or series.
    /// </summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the year.
    /// </summary>
    [Range(1870, 2200)]
    public int? Year { get; set; }

    /// <summary>
    /// Gets or sets the id at TMDb.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int? TmdbId { get; set; }

    /// <summary>
    /// Gets or sets the number of the season.
    /// </summary>
    [Range(0, 9999)]
    public int? Season { get; set; }

    /// <summary>
    /// Gets or sets the number of the disc within the season.
    /// </summary>
    [Range(1, 999)]
    public int? Disc { get; set; }

    /// <summary>
    /// Gets or sets the number of the first episode, needed if an earlier disc of the season is missing.
    /// </summary>
    [Range(1, 9999)]
    public int? FirstEpisode { get; set; }
}
