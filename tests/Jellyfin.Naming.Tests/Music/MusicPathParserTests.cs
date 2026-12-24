using Emby.Naming.Audio;
using Xunit;

namespace Jellyfin.Naming.Tests.Music;

public class MusicPathParserTests
{
    [Theory]
    [InlineData("Queen/A Night at the Opera (1975)/11 - Bohemian Rhapsody.mp3", "Queen", "A Night at the Opera", 1975, null, 11, "Bohemian Rhapsody")]
    [InlineData("Rock/Queen/1975 - A Night at the Opera [FLAC]/11. Bohemian Rhapsody.flac", "Queen", "A Night at the Opera", 1975, null, 11, "Bohemian Rhapsody")]
    [InlineData("Queen/Live Killers/CD2/03 Spread Your Wings.mp3", "Queen", "Live Killers", null, 2, 3, "Spread Your Wings")]
    [InlineData("Queen/Live Killers CD 1/12 Now I'm Here.mp3", "Queen", "Live Killers", null, 1, 12, "Now I'm Here")]
    [InlineData("Queen/Best of/1-04 Killer Queen.mp3", "Queen", "Best of", null, 1, 4, "Killer Queen")]
    [InlineData("Queen/Best of/Queen - Killer Queen.mp3", "Queen", "Best of", null, null, null, "Killer Queen")]
    [InlineData("Queen/Best of/Queen - Best of - 04 - Killer Queen.mp3", "Queen", "Best of", null, null, 4, "Killer Queen")]
    [InlineData("Queen/Best of/04 - Killer Queen - Live.mp3", "Queen", "Best of", null, null, 4, "Killer Queen - Live")]
    [InlineData("Queen - Innuendo (1991)/01_Innuendo.mp3", "Queen", "Innuendo", 1991, null, 1, "Innuendo")]
    [InlineData("Nena/Nena/99 Luftballons.mp3", "Nena", "Nena", null, null, null, "99 Luftballons")]
    [InlineData("Youssou N'Dour/The Guide/7 Seconds.mp3", "Youssou N'Dour", "The Guide", null, null, null, "7 Seconds")]
    [InlineData("Queen/Killer Queen.mp3", "Queen", null, null, null, null, "Killer Queen")]
    [InlineData("Queen/Queen feat. David Bowie - Under Pressure.mp3", "Queen feat. David Bowie", null, null, null, null, "Under Pressure")]
    [InlineData("Party/Nena - 99 Luftballons.mp3", "Nena", null, null, null, null, "99 Luftballons")]
    [InlineData("Kuschelrock/03 - Nena - Leuchtturm.mp3", "Nena", "Kuschelrock", null, null, 3, "Leuchtturm")]
    [InlineData("Innuendo/01 Innuendo.mp3", null, "Innuendo", null, null, 1, "Innuendo")]
    [InlineData("Nena - 99 Luftballons (Official Video).mp3", "Nena", null, null, null, null, "99 Luftballons")]
    [InlineData("Sampler/Bravo Hits 1/05 - Nena - Leuchtturm.mp3", "Nena", "Bravo Hits 1", null, null, 5, "Leuchtturm")]
    [InlineData("Taylor Swift/1989/02 - Blank Space.mp3", "Taylor Swift", "1989", null, null, 2, "Blank Space")]
    public void Parse_Path_ReturnsData(string path, string? artist, string? album, int? year, int? disc, int? track, string title)
    {
        var info = MusicPathParser.Parse("/music/" + path, "/music");

        Assert.Equal((artist, album, year, disc, track, title), (info.Artist, info.Album, info.Year, info.DiscNumber, info.TrackNumber, info.Title));
    }

    [Theory]
    [InlineData("Track 01", true)]
    [InlineData("Titel 3", true)]
    [InlineData("01", true)]
    [InlineData("1999 Party", false)]
    [InlineData("Track of my Tears", false)]
    public void IsPlaceholder_Title_Expected(string title, bool expected)
        => Assert.Equal(expected, MusicPathParser.IsPlaceholder(title));
}
