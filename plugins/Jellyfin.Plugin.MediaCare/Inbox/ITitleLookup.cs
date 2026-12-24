using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.MediaCare.Inbox;

/// <summary>
/// Searches for movies and series.
/// </summary>
public interface ITitleLookup
{
    /// <summary>
    /// Searches by name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="year">The year, if known.</param>
    /// <param name="isSeries">Whether to search for series instead of movies.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The best results.</returns>
    Task<IReadOnlyList<TitleCandidate>> SearchAsync(string name, int? year, bool isSeries, CancellationToken cancellationToken);
}
