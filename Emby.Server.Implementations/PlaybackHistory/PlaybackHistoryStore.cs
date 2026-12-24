using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MediaBrowser.Common.Configuration;
using Microsoft.Data.Sqlite;

namespace Emby.Server.Implementations.PlaybackHistory;

/// <summary>
/// Saves every playback, whereas Jellyfin itself only knows the number and the last date.
/// </summary>
/// <remarks>
/// The data is kept in its own file, so that the database of Jellyfin stays compatible with the original version.
/// </remarks>
public class PlaybackHistoryStore
{
    private const string Schema = """
        PRAGMA journal_mode = WAL;
        CREATE TABLE IF NOT EXISTS Plays (
            Id INTEGER PRIMARY KEY,
            UserId TEXT NOT NULL,
            ItemId TEXT NOT NULL,
            ItemType TEXT NOT NULL,
            Name TEXT,
            Artist TEXT,
            Album TEXT,
            Date INTEGER NOT NULL,
            PositionTicks INTEGER,
            RunTimeTicks INTEGER,
            IsCompleted INTEGER NOT NULL,
            Client TEXT,
            Device TEXT);
        CREATE INDEX IF NOT EXISTS PlaysByUserAndDate ON Plays (UserId, Date);
        """;

    private readonly string _connectionString;
    private readonly object _lock = new();
    private bool _isInitialized;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaybackHistoryStore"/> class.
    /// </summary>
    /// <param name="applicationPaths">The application paths.</param>
    public PlaybackHistoryStore(IApplicationPaths applicationPaths)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(applicationPaths.DataPath, "playback-history.db")
        }.ToString();
    }

    /// <summary>
    /// Adds a playback.
    /// </summary>
    /// <param name="entry">The playback.</param>
    public void Add(PlaybackHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Plays (UserId, ItemId, ItemType, Name, Artist, Album, Date, PositionTicks, RunTimeTicks, IsCompleted, Client, Device)
            VALUES ($userId, $itemId, $itemType, $name, $artist, $album, $date, $position, $runTime, $isCompleted, $client, $device)
            """;
        AddParameter(command, "$userId", Format(entry.UserId));
        AddParameter(command, "$itemId", Format(entry.ItemId));
        AddParameter(command, "$itemType", entry.ItemType);
        AddParameter(command, "$name", entry.Name);
        AddParameter(command, "$artist", entry.Artist);
        AddParameter(command, "$album", entry.Album);
        AddParameter(command, "$date", new DateTimeOffset(entry.Date).ToUnixTimeSeconds());
        AddParameter(command, "$position", entry.PositionTicks);
        AddParameter(command, "$runTime", entry.RunTimeTicks);
        AddParameter(command, "$isCompleted", entry.IsCompleted ? 1 : 0);
        AddParameter(command, "$client", entry.Client);
        AddParameter(command, "$device", entry.Device);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Counts how often the items have been played to the end.
    /// </summary>
    /// <param name="userId">The id of the user.</param>
    /// <param name="since">The start of the period.</param>
    /// <returns>The number of playbacks by item.</returns>
    public Dictionary<Guid, int> GetPlayCounts(Guid userId, DateTime since)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT ItemId, COUNT(*) FROM Plays WHERE UserId = $userId AND Date >= $since AND IsCompleted = 1 GROUP BY ItemId";
        AddParameter(command, "$userId", Format(userId));
        AddParameter(command, "$since", new DateTimeOffset(since).ToUnixTimeSeconds());

        var counts = new Dictionary<Guid, int>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            counts[Guid.Parse(reader.GetString(0))] = reader.GetInt32(1);
        }

        return counts;
    }

    private static string Format(Guid id)
        => id.ToString("N", CultureInfo.InvariantCulture);

    private static void AddParameter(SqliteCommand command, string name, object? value)
        => command.Parameters.AddWithValue(name, value ?? DBNull.Value);

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        lock (_lock)
        {
            if (!_isInitialized)
            {
                using var command = connection.CreateCommand();
                command.CommandText = Schema;
                command.ExecuteNonQuery();
                _isInitialized = true;
            }
        }

        return connection;
    }
}
