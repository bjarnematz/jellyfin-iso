using System.Collections.Generic;

namespace Emby.Server.Implementations.SmartPlaylists;

/// <summary>
/// The rule for a playlist. Songs have to fulfill all conditions, but only one entry of each list.
/// </summary>
public class SmartPlaylistRule
{
    /// <summary>
    /// Gets or sets the name of the playlist.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the playlist exists.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the names of the users. If empty, every user who listens to music gets the playlist.
    /// </summary>
    public IReadOnlyList<string> Users { get; set; } = [];

    /// <summary>
    /// Gets or sets the genres.
    /// </summary>
    public IReadOnlyList<string> Genres { get; set; } = [];

    /// <summary>
    /// Gets or sets the genres which are not allowed.
    /// </summary>
    public IReadOnlyList<string> ExcludeGenres { get; set; } = [];

    /// <summary>
    /// Gets or sets the artists.
    /// </summary>
    public IReadOnlyList<string> Artists { get; set; } = [];

    /// <summary>
    /// Gets or sets the tags.
    /// </summary>
    public IReadOnlyList<string> Tags { get; set; } = [];

    /// <summary>
    /// Gets or sets a text which the path has to contain, such as the name of a folder.
    /// </summary>
    public string? PathContains { get; set; }

    /// <summary>
    /// Gets or sets the first year.
    /// </summary>
    public int? YearFrom { get; set; }

    /// <summary>
    /// Gets or sets the last year.
    /// </summary>
    public int? YearTo { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the song is a favorite.
    /// </summary>
    public bool? IsFavorite { get; set; }

    /// <summary>
    /// Gets or sets the minimum number of playbacks.
    /// </summary>
    public int? MinPlayCount { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of playbacks.
    /// </summary>
    public int? MaxPlayCount { get; set; }

    /// <summary>
    /// Gets or sets the period in days in which playbacks count. If empty, all playbacks count.
    /// </summary>
    public int? PlayCountDays { get; set; }

    /// <summary>
    /// Gets or sets the number of days in which the song must not have been played.
    /// </summary>
    public int? NotPlayedForDays { get; set; }

    /// <summary>
    /// Gets or sets the number of days in which the song has to be added.
    /// </summary>
    public int? AddedWithinDays { get; set; }

    /// <summary>
    /// Gets or sets the minimum duration in minutes.
    /// </summary>
    public double? MinMinutes { get; set; }

    /// <summary>
    /// Gets or sets the maximum duration in minutes.
    /// </summary>
    public double? MaxMinutes { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of songs by the same artist.
    /// </summary>
    public int? MaxPerArtist { get; set; }

    /// <summary>
    /// Gets or sets the order.
    /// </summary>
    public SmartPlaylistSort Sort { get; set; } = SmartPlaylistSort.Random;

    /// <summary>
    /// Gets or sets the maximum number of songs.
    /// </summary>
    public int Limit { get; set; } = 100;
}
