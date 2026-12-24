using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jellyfin.Plugin.MediaCare.LibraryCheck;

/// <summary>
/// Something in the library that needs attention.
/// </summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="Name">The name of the movie or series.</param>
/// <param name="Details">More about the problem.</param>
/// <param name="Items">The affected items.</param>
public record LibraryProblem(LibraryProblemKind Kind, string Name, string? Details, IReadOnlyList<LibraryProblemItem> Items)
{
    /// <summary>
    /// Gets the key under which the problem can be hidden. It changes when other items are affected.
    /// </summary>
    public string Key => string.Create(CultureInfo.InvariantCulture, $"{Kind}:{string.Join(',', Items.Select(i => i.Id.ToString("N")).Order(StringComparer.Ordinal))}");
}
