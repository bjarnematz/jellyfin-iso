using System;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// The disc can't be sorted. The message is shown to the user.
/// </summary>
public class InboxException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="InboxException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    public InboxException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="InboxException"/> class.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public InboxException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="InboxException"/> class.
    /// </summary>
    public InboxException()
    {
    }
}
