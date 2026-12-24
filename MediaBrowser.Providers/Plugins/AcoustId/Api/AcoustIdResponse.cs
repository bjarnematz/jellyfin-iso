using System.Collections.Generic;

namespace MediaBrowser.Providers.Plugins.AcoustId.Api;

/// <summary>
/// The response of a search by fingerprint.
/// </summary>
/// <param name="Status">The status, which is "ok" or "error".</param>
/// <param name="Results">The results.</param>
public sealed record AcoustIdResponse(string? Status, IReadOnlyList<AcoustIdResult>? Results);
