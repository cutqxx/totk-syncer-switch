using TotkSync.App.Appearance;

namespace TotkSync.Tests.App;

public class SkyChoiceTests
{
    [Theory]
    [InlineData("04:59", SkyTheme.Night)]
    [InlineData("05:00", SkyTheme.Sunset)]
    [InlineData("06:59", SkyTheme.Sunset)]
    [InlineData("07:00", SkyTheme.Day)]
    [InlineData("16:59", SkyTheme.Day)]
    [InlineData("17:00", SkyTheme.Sunset)]
    [InlineData("20:59", SkyTheme.Sunset)]
    [InlineData("21:00", SkyTheme.Night)]
    [InlineData("00:00", SkyTheme.Night)]
    public void Auto_follows_the_clock(string time, SkyTheme expected)
    {
        Assert.Equal(expected, SkyChoice.Resolve(null, TimeOnly.Parse(time)));
        Assert.Equal(expected, SkyChoice.Resolve("auto", TimeOnly.Parse(time)));
    }

    [Theory]
    [InlineData("day", SkyTheme.Day)]
    [InlineData("sunset", SkyTheme.Sunset)]
    [InlineData("night", SkyTheme.Night)]
    [InlineData(" Night ", SkyTheme.Night)]
    public void A_chosen_sky_ignores_the_clock(string stored, SkyTheme expected)
    {
        Assert.Equal(expected, SkyChoice.Resolve(stored, new TimeOnly(12, 0)));
        Assert.Equal(expected, SkyChoice.Resolve(stored, new TimeOnly(23, 0)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("storm")]
    public void A_missing_or_unknown_value_is_auto(string? stored)
    {
        Assert.Equal(SkyChoice.Auto, SkyChoice.Normalize(stored));
        Assert.Equal(SkyTheme.Day, SkyChoice.Resolve(stored, new TimeOnly(12, 0)));
    }

    [Fact]
    public void Auto_is_stored_as_no_value_and_the_others_as_themselves()
    {
        Assert.Null(SkyChoice.ToStored(SkyChoice.Auto));
        Assert.Equal("day", SkyChoice.ToStored(SkyChoice.Day));
        Assert.Equal("night", SkyChoice.ToStored("Night"));
    }

    [Fact]
    public void The_settings_list_offers_auto_first_then_each_sky()
    {
        Assert.Equal(["auto", "day", "sunset", "night"], SkyChoice.Options.Select(option => option.Value));
        Assert.Equal("Auto (follows the clock)", SkyChoice.Options[0].ToString());
    }

    [Theory]
    [InlineData(true, true, true, false, true)]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, true, true, true, false)]
    public void The_sky_moves_only_when_nothing_asks_it_to_hold_still(
        bool settingOn, bool windowsAnimationsOn, bool windowVisible, bool gameRunning, bool expected)
    {
        Assert.Equal(expected, BackdropMotion.IsOn(settingOn, windowsAnimationsOn, windowVisible, gameRunning));
    }
}
