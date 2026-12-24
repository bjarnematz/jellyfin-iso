using System.Collections.Generic;

namespace MediaBrowser.Controller.MediaEncoding;

/// <summary>
/// Finds the bonus features of a movie on a disc.
/// </summary>
public interface IDiscExtraFinder
{
    /// <summary>
    /// Gets the bonus features on a disc.
    /// </summary>
    /// <param name="path">The path to a DVD image or to a DVD or Blu-ray folder.</param>
    /// <returns>The bonus features in the order of the disc, empty if the disc can't be read.</returns>
    IReadOnlyList<DiscExtra> GetExtras(string path);
}
