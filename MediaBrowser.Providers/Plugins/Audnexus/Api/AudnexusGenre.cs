namespace MediaBrowser.Providers.Plugins.Audnexus.Api;

/// <summary>
/// A genre.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Type">The type, which is "genre" or "tag".</param>
public sealed record AudnexusGenre(string Name, string? Type);
