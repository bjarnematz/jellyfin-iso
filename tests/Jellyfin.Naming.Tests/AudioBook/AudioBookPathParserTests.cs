using Emby.Naming.AudioBook;
using Xunit;

namespace Jellyfin.Naming.Tests.AudioBook;

public class AudioBookPathParserTests
{
    [Theory]
    [InlineData("/b/TKKG/001 - Die Jagd nach den Millionendieben.mp3", "Die Jagd nach den Millionendieben", "TKKG", 1)]
    [InlineData("/b/Hörspiele/TKKG/TKKG 002 - Der blinde Hellseher.mp3", "Der blinde Hellseher", "TKKG", 2)]
    [InlineData("/b/Die drei Fragezeichen/Folge 12 - Der seltsame Wecker.mp3", "Der seltsame Wecker", "Die drei Fragezeichen", 12)]
    [InlineData("/b/Die drei ???/Die drei ??? - 015 - Rasender Löwe.mp3", "Rasender Löwe", "Die drei ???", 15)]
    [InlineData("/b/DDF/Die drei ??? - 015 - Rasender Löwe.mp3", "Rasender Löwe", "Die drei ???", 15)]
    [InlineData("/b/Die drei ???/200 Feuriges Auge.mp3", "Feuriges Auge", "Die drei ???", 200)]
    [InlineData("/b/Die drei ???/029 - Die Originalmusik (1981).mp3", "Die Originalmusik", "Die drei ???", 29)]
    [InlineData("/b/TKKG - 001 - Die Jagd.mp3", "Die Jagd", "TKKG", 1)]
    [InlineData("/b/Reihe/Ohne Nummer.mp3", "Ohne Nummer", null, null)]
    [InlineData("/b/1984.m4b", "1984", null, null)]
    public void ParsePath_File_FindsSeries(string path, string title, string? series, int? index)
    {
        var info = AudioBookPathParser.ParsePath(path, false, "/b");

        Assert.Equal(title, info.Title);
        Assert.Equal(series, info.SeriesName);
        Assert.Equal(index, info.SeriesIndex);
        Assert.Null(info.Author);
    }

    [Theory]
    [InlineData("/b/Autor/Buch", "Buch", null, null, null, "Autor", null)]
    [InlineData("/b/Buch", "Buch", null, null, null, null, null)]
    [InlineData("/b/Autor/Reihe/Vol 1 - 1994 - Titel {Sprecher}", "Titel", "Reihe", 1, 1994, "Autor", "Sprecher")]
    [InlineData("/b/Autor/Reihe/02 - Titel", "Titel", "Reihe", 2, null, "Autor", null)]
    [InlineData("/b/Autor/Reihe/Titel (2003)", "Titel", "Reihe", null, 2003, "Autor", null)]
    [InlineData("/b/Hörspiele/TKKG/001 - Die Jagd", "Die Jagd", "TKKG", 1, null, null, null)]
    [InlineData("/b/Autor/Autor - Titel", "Titel", null, null, null, "Autor", null)]
    [InlineData("/b/Autor/100 Jahre Einsamkeit", "100 Jahre Einsamkeit", null, null, null, "Autor", null)]
    [InlineData("/b/Autor/20.000 Meilen unter dem Meer", "20.000 Meilen unter dem Meer", null, null, null, "Autor", null)]
    [InlineData("/b/George Orwell/1984", "1984", null, null, null, "George Orwell", null)]
    public void ParsePath_Folder_FindsEverything(string path, string title, string? series, int? index, int? year, string? author, string? narrator)
    {
        Assert.Equal(new AudioBookPathInfo(title, series, index, year, author, narrator), AudioBookPathParser.ParsePath(path, true, "/b/"));
    }

    [Theory]
    [InlineData("CD1", true, "", 1)]
    [InlineData("CD 02", true, "", 2)]
    [InlineData("Titel - CD 3", true, "Titel", 3)]
    [InlineData("Titel (Disc 1 of 5)", true, "Titel", 1)]
    [InlineData("Teil 1", false, "Teil 1", 0)]
    [InlineData("ABCD 1", false, "ABCD 1", 0)]
    public void TryParseDisc_Name_SplitsNumber(string name, bool expected, string title, int number)
    {
        Assert.Equal(expected, AudioBookPathParser.TryParseDisc(name, out var actualTitle, out var actualNumber));
        Assert.Equal(title, actualTitle);
        Assert.Equal(number, actualNumber);
    }
}
