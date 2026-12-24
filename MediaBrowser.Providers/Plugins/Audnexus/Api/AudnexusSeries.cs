namespace MediaBrowser.Providers.Plugins.Audnexus.Api;

/// <summary>
/// The series of an audiobook.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Position">The number of the book, which can contain text.</param>
public sealed record AudnexusSeries(string Name, string? Position);
