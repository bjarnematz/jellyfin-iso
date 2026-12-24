using System.Collections.Generic;

namespace MediaBrowser.Controller.MediaEncoding;

/// <summary>
/// Finds the episodes of a series on a disc.
/// </summary>
public interface IDiscEpisodeFinder
{
    /// <summary>
    /// Gets the episodes on a disc.
    /// </summary>
    /// <param name="path">The path to a DVD image or to a DVD or Blu-ray folder.</param>
    /// <returns>The episodes in the order of the disc, empty if the disc can't be read.</returns>
    IReadOnlyList<DiscEpisode> GetEpisodes(string path);
}
