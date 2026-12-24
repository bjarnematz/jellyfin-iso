using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Emby.Server.Implementations.SmartPlaylists;

/// <summary>
/// Remembers which playlists have been created for the rules, so that no other playlist is ever changed.
/// </summary>
public class SmartPlaylistState
{
    private readonly string _path;
    private readonly Dictionary<string, Guid> _playlists;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmartPlaylistState"/> class.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    public SmartPlaylistState(string path)
    {
        _path = path;
        _playlists = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, Guid>>(File.ReadAllText(path)) ?? [] : [];
    }

    /// <summary>
    /// Gets the keys of all playlists.
    /// </summary>
    public IReadOnlyCollection<string> Keys => _playlists.Keys;

    /// <summary>
    /// Gets the key of a playlist.
    /// </summary>
    /// <param name="userId">The id of the user.</param>
    /// <param name="ruleName">The name of the rule.</param>
    /// <returns>The key.</returns>
    public static string GetKey(Guid userId, string ruleName)
        => $"{userId:N}/{ruleName}";

    /// <summary>
    /// Gets the id of a playlist.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The id, or <c>null</c> if the playlist hasn't been created.</returns>
    public Guid? Get(string key)
        => _playlists.TryGetValue(key, out var id) ? id : null;

    /// <summary>
    /// Saves the id of a playlist.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="playlistId">The id, or <c>null</c> to forget the playlist.</param>
    public void Set(string key, Guid? playlistId)
    {
        if (playlistId.HasValue)
        {
            _playlists[key] = playlistId.Value;
        }
        else
        {
            _playlists.Remove(key);
        }

        File.WriteAllText(_path, JsonSerializer.Serialize(_playlists));
    }
}
