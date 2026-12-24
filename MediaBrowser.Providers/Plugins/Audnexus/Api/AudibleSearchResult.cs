using System.Collections.Generic;

namespace MediaBrowser.Providers.Plugins.Audnexus.Api;

/// <summary>
/// The result of a search in the Audible catalog.
/// </summary>
/// <param name="Products">The audiobooks.</param>
public sealed record AudibleSearchResult(IReadOnlyList<AudibleProduct>? Products);
