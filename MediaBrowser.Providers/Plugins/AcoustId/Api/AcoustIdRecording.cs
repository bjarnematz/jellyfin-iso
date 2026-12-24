using System.Collections.Generic;

namespace MediaBrowser.Providers.Plugins.AcoustId.Api;

/// <summary>
/// A recording on MusicBrainz.
/// </summary>
/// <param name="Id">The MusicBrainz id.</param>
/// <param name="Title">The title.</param>
/// <param name="Artists">The artists.</param>
/// <param name="Sources">The number of files with this recording which have been submitted by users.</param>
public sealed record AcoustIdRecording(string Id, string? Title, IReadOnlyList<AcoustIdArtist>? Artists, int Sources);
