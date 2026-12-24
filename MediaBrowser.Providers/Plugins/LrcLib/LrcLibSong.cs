namespace MediaBrowser.Providers.Plugins.LrcLib;

/// <summary>
/// The lyrics of a song on LRCLIB.
/// </summary>
/// <param name="Id">The id.</param>
/// <param name="TrackName">The title.</param>
/// <param name="ArtistName">The artist.</param>
/// <param name="AlbumName">The album.</param>
/// <param name="Duration">The duration in seconds.</param>
/// <param name="PlainLyrics">The lyrics.</param>
/// <param name="SyncedLyrics">The lyrics with the time of each line.</param>
public sealed record LrcLibSong(long Id, string? TrackName, string? ArtistName, string? AlbumName, double? Duration, string? PlainLyrics, string? SyncedLyrics);
