namespace Jellyfin.Plugin.MediaCare.LibraryCheck;

/// <summary>
/// What can be wrong with an item.
/// </summary>
public enum LibraryProblemKind
{
    /// <summary>
    /// The file is missing or can't be played.
    /// </summary>
    Unreadable,

    /// <summary>
    /// A part of a disc is missing, most likely because the copy was interrupted.
    /// </summary>
    Incomplete,

    /// <summary>
    /// The metadata providers don't know the item.
    /// </summary>
    Unidentified,

    /// <summary>
    /// The number of an episode is unknown.
    /// </summary>
    EpisodeWithoutNumber,

    /// <summary>
    /// There is no audio in the preferred language.
    /// </summary>
    LanguageMissing,

    /// <summary>
    /// The library has the same movie or episode several times.
    /// </summary>
    Duplicate
}
