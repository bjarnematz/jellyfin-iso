using System.Collections.Generic;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// The state of the inbox.
/// </summary>
/// <param name="Folder">The path to the inbox.</param>
/// <param name="Discs">The discs.</param>
/// <param name="MovieFolders">The folders of the movie libraries.</param>
/// <param name="SeriesFolders">The folders of the series libraries.</param>
/// <param name="History">The latest moves, the newest one first.</param>
public record InboxState(
    string Folder,
    IReadOnlyList<InboxDisc> Discs,
    IReadOnlyList<string> MovieFolders,
    IReadOnlyList<string> SeriesFolders,
    IReadOnlyList<MoveRecord> History);
