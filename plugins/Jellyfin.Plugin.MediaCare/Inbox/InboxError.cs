namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// An error that is shown to the user.
/// </summary>
/// <param name="Message">The message.</param>
public record InboxError(string Message);
