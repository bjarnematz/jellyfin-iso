namespace MediaBrowser.MediaEncoding.Discs;

/// <summary>
/// A stream which the disc announces for a title.
/// </summary>
/// <param name="Id">The stream id inside of the MPEG container.</param>
/// <param name="Codec">The FFmpeg name of the codec, or <c>null</c> if it has to be detected.</param>
/// <param name="Language">The ISO 639-2 language code, if known.</param>
internal sealed record DiscStream(int Id, string? Codec, string? Language)
{
    /// <summary>
    /// Gets a value indicating whether the stream is an audio track.
    /// </summary>
    public bool IsAudio { get; init; }

    /// <summary>
    /// Gets a description of the content, for example for commentary tracks.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Gets a value indicating whether the stream is a subtitle that should always be shown.
    /// </summary>
    public bool IsForced { get; init; }

    /// <summary>
    /// Gets the data needed to initialize the decoder.
    /// </summary>
    public byte[]? ExtraData { get; init; }
}
