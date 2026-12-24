using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.MediaCare.LibraryCheck;

/// <summary>
/// The result of a check.
/// </summary>
public class LibraryReport
{
    /// <summary>
    /// Gets or sets the time of the last check.
    /// </summary>
    public DateTime? CheckedAt { get; set; }

    /// <summary>
    /// Gets or sets the number of checked movies and episodes.
    /// </summary>
    public int CheckedItems { get; set; }

    /// <summary>
    /// Gets or sets the problems.
    /// </summary>
    public IReadOnlyList<LibraryProblem> Problems { get; set; } = [];

    /// <summary>
    /// Gets or sets the keys of the problems which the user doesn't want to see.
    /// </summary>
    public IReadOnlyList<string> HiddenKeys { get; set; } = [];
}
