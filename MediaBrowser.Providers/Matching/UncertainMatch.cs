using System;
using System.Collections.Generic;

namespace MediaBrowser.Providers.Matching;

/// <summary>
/// An item for which an online service only found results which are not similar enough.
/// </summary>
/// <param name="Path">The path of the item.</param>
/// <param name="Provider">The name of the service.</param>
/// <param name="Date">The date of the search.</param>
/// <param name="Candidates">The results.</param>
public sealed record UncertainMatch(string Path, string Provider, DateTime Date, IReadOnlyList<MatchCandidate> Candidates);
