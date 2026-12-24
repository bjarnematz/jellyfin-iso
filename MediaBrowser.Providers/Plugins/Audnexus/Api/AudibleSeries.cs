namespace MediaBrowser.Providers.Plugins.Audnexus.Api;

/// <summary>
/// The series of an audiobook in the Audible catalog.
/// </summary>
/// <param name="Title">The name.</param>
/// <param name="Sequence">The number of the book, which can contain text.</param>
public sealed record AudibleSeries(string? Title, string? Sequence);
