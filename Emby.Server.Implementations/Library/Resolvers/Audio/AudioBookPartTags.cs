using System;

namespace Emby.Server.Implementations.Library.Resolvers.Audio;

/// <summary>
/// The tags which decide whether files belong to the same audiobook.
/// </summary>
/// <param name="Album">The album.</param>
/// <param name="DiscNumber">The number of the disc.</param>
/// <param name="TrackNumber">The number of the track.</param>
/// <param name="Duration">The duration, or <c>null</c> if it is unknown.</param>
public record AudioBookPartTags(string? Album = null, int? DiscNumber = null, int? TrackNumber = null, TimeSpan? Duration = null);
