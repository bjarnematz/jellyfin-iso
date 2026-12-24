using System.Collections.Generic;

namespace MediaBrowser.Providers.Plugins.AcoustId.Api;

/// <summary>
/// A fingerprint which is similar to that of the file.
/// </summary>
/// <param name="Id">The AcoustID.</param>
/// <param name="Score">The similarity between 0 and 1.</param>
/// <param name="Recordings">The recordings on MusicBrainz.</param>
public sealed record AcoustIdResult(string? Id, double Score, IReadOnlyList<AcoustIdRecording>? Recordings);
