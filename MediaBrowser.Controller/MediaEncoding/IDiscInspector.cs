namespace MediaBrowser.Controller.MediaEncoding;

/// <summary>
/// Tells what is on a disc.
/// </summary>
public interface IDiscInspector
{
    /// <summary>
    /// Reads the structure of a disc.
    /// </summary>
    /// <param name="path">The path to a DVD image or to a DVD or Blu-ray folder.</param>
    /// <returns>The description, or <c>null</c> if the path isn't a readable disc.</returns>
    DiscDescription? Inspect(string path);
}
