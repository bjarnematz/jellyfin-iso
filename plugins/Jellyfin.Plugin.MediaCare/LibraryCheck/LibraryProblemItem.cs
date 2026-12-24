using System;

namespace Jellyfin.Plugin.MediaCare.LibraryCheck;

/// <summary>
/// An item with a problem.
/// </summary>
/// <param name="Id">The item id.</param>
/// <param name="Name">The name.</param>
/// <param name="Path">The path to the file or disc.</param>
public record LibraryProblemItem(Guid Id, string Name, string? Path);
