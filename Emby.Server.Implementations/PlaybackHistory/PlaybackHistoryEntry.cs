using System;

namespace Emby.Server.Implementations.PlaybackHistory;

/// <summary>
/// A song or an audiobook which has been played.
/// </summary>
/// <param name="UserId">The id of the user.</param>
/// <param name="ItemId">The id of the item.</param>
/// <param name="ItemType">The type of the item.</param>
/// <param name="Name">The title, which is still known after the file has been removed.</param>
/// <param name="Artist">The artist.</param>
/// <param name="Album">The album.</param>
/// <param name="Date">The time at which the playback stopped.</param>
/// <param name="PositionTicks">The position at which the playback stopped.</param>
/// <param name="RunTimeTicks">The duration.</param>
/// <param name="IsCompleted">Whether the item has been played to the end.</param>
/// <param name="Client">The app.</param>
/// <param name="Device">The device.</param>
public sealed record PlaybackHistoryEntry(
    Guid UserId,
    Guid ItemId,
    string ItemType,
    string? Name,
    string? Artist,
    string? Album,
    DateTime Date,
    long? PositionTicks,
    long? RunTimeTicks,
    bool IsCompleted,
    string? Client,
    string? Device);
