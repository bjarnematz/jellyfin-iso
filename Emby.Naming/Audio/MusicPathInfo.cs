namespace Emby.Naming.Audio;

/// <summary>
/// The data of a song which can be read from its path.
/// </summary>
public class MusicPathInfo
{
    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public required string Title { get; set; }

    /// <summary>
    /// Gets or sets the artist.
    /// </summary>
    public string? Artist { get; set; }

    /// <summary>
    /// Gets or sets the artist of the album.
    /// </summary>
    public string? AlbumArtist { get; set; }

    /// <summary>
    /// Gets or sets the album.
    /// </summary>
    public string? Album { get; set; }

    /// <summary>
    /// Gets or sets the year.
    /// </summary>
    public int? Year { get; set; }

    /// <summary>
    /// Gets or sets the number of the track.
    /// </summary>
    public int? TrackNumber { get; set; }

    /// <summary>
    /// Gets or sets the number of the disc.
    /// </summary>
    public int? DiscNumber { get; set; }
}
