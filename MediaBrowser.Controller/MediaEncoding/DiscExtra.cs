using System;

namespace MediaBrowser.Controller.MediaEncoding;

/// <summary>
/// A bonus feature on a disc.
/// </summary>
/// <param name="TitleNumber">The DVD title number or the Blu-ray playlist number.</param>
/// <param name="Duration">The run time.</param>
public readonly record struct DiscExtra(int TitleNumber, TimeSpan Duration);
