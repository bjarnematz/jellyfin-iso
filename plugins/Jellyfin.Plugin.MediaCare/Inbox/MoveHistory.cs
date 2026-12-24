using System.Collections.Generic;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// All moves, the latest one last.
/// </summary>
public class MoveHistory
{
    /// <summary>
    /// Gets or sets the moves.
    /// </summary>
    public IReadOnlyList<MoveRecord> Moves { get; set; } = [];
}
