namespace MediaBrowser.Controller.MediaEncoding;

/// <summary>
/// An episode on a disc.
/// </summary>
/// <param name="TitleNumber">The DVD title number or the Blu-ray playlist number.</param>
/// <param name="EpisodeCount">The number of episodes in the title, which is more than one for double episodes.</param>
public readonly record struct DiscEpisode(int TitleNumber, int EpisodeCount);
