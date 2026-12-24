namespace MediaBrowser.Providers.Matching;

/// <summary>
/// A result of an online service.
/// </summary>
/// <param name="Id">The id which can be entered for the item to choose this result.</param>
/// <param name="Description">The title, artist and other data which help to choose.</param>
/// <param name="Score">The similarity between 0 and 1.</param>
public sealed record MatchCandidate(string Id, string Description, double Score);
