using Jellyfin.Plugin.MediaCare.Inbox;
using Xunit;

namespace Jellyfin.Plugin.MediaCare.Tests;

public class DiscNameTests
{
    [Theory]
    [InlineData("Aquaman (2018)", "Aquaman", 2018, null, null)]
    [InlineData("Aquaman - Lost Kingdom (2023)", "Aquaman - Lost Kingdom", 2023, null, null)]
    [InlineData("Magic Silver 2 (2011)", "Magic Silver 2", 2011, null, null)]
    [InlineData("Familie Feuerstein (1960) Staffel 2 Disk 1", "Familie Feuerstein", 1960, 2, 1)]
    [InlineData("Mammutland (2002) disk-1", "Mammutland", 2002, null, 1)]
    [InlineData("The Misfit of Demon King Academy (2020) [DVD 2]", "The Misfit of Demon King Academy", 2020, null, 2)]
    [InlineData("Tom und Jerry Classic Collection 1", "Tom und Jerry Classic Collection 1", null, null, null)]
    [InlineData("FEUERSTEIN_S2_D1", "FEUERSTEIN", null, 2, 1)]
    [InlineData("Game.of.Thrones.S01D03", "Game of Thrones", null, 1, 3)]
    [InlineData("1917", "1917", null, null, null)]
    public void Parse_Name_ReturnsParts(string name, string title, int? year, int? season, int? disc)
        => Assert.Equal(new DiscName(title, year, season, disc), DiscName.Parse(name));
}
