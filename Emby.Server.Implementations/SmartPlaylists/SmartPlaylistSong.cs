using System;
using MediaBrowser.Controller.Entities.Audio;

namespace Emby.Server.Implementations.SmartPlaylists;

/// <summary>
/// A song with the data of a user.
/// </summary>
/// <param name="Audio">The song.</param>
/// <param name="IsFavorite">Whether the song is a favorite of the user.</param>
/// <param name="PlayCount">The number of playbacks.</param>
/// <param name="LastPlayed">The date of the last playback.</param>
public sealed record SmartPlaylistSong(Audio Audio, bool IsFavorite, int PlayCount, DateTime? LastPlayed);
