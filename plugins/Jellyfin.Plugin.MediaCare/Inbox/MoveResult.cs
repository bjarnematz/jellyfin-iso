namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// The result of a move.
/// </summary>
/// <param name="Path">The new path of the disc.</param>
public record MoveResult(string Path);
