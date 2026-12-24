namespace Emby.Server.Implementations.SmartPlaylists;

/// <summary>
/// The order of the songs in a playlist, which also decides which songs are chosen if there are too many.
/// </summary>
public enum SmartPlaylistSort
{
    /// <summary>
    /// Another order each day.
    /// </summary>
    Random,

    /// <summary>
    /// Artist, year, album and track number.
    /// </summary>
    Artist,

    /// <summary>
    /// The title.
    /// </summary>
    Name,

    /// <summary>
    /// The year, oldest first.
    /// </summary>
    Year,

    /// <summary>
    /// The newest files first.
    /// </summary>
    Added,

    /// <summary>
    /// The songs which haven't been played for the longest time first.
    /// </summary>
    LastPlayed,

    /// <summary>
    /// The most played songs first. If the rule has a period, only playbacks within it count.
    /// </summary>
    PlayCount
}
