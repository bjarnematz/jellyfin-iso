using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// A disc that was moved into the library.
/// </summary>
/// <param name="Id">The id of the move.</param>
/// <param name="MovedAt">The time.</param>
/// <param name="Source">The previous path.</param>
/// <param name="Target">The path in the library.</param>
/// <param name="CreatedFolders">The folders created for the disc, the innermost one first.</param>
public record MoveRecord(Guid Id, DateTime MovedAt, string Source, string Target, IReadOnlyList<string> CreatedFolders)
{
    /// <summary>
    /// Gets the time at which the move was undone.
    /// </summary>
    public DateTime? UndoneAt { get; init; }
}
