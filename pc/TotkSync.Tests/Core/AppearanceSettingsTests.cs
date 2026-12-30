using TotkSync.Core.Settings;
using TotkSync.Tests.Support;

namespace TotkSync.Tests.Core;

public class AppearanceSettingsTests
{
    private readonly TempDir _temp = new();

    private string SettingsPath => _temp.Combine("settings.json");

    [Fact]
    public void A_settings_file_from_before_the_sky_loads_with_auto_and_motion_following_windows()
    {
        using var _ = _temp;
        File.WriteAllText(SettingsPath, """{ "port": 8765, "keep_backups": 20 }""");

        var settings = new SettingsStore(SettingsPath).Load();

        Assert.Null(settings.Sky);
        Assert.Null(settings.AnimateBackground);
    }

    [Fact]
    public async Task The_sky_and_motion_are_saved_and_raise_only_the_appearance_event()
    {
        using var _ = _temp;
        var session = new SettingsSession(new SettingsStore(SettingsPath), new LauncherSettings(Port: 9000));
        var appearanceChanges = 0;
        var settingsChanges = 0;
        session.AppearanceChanged += () => appearanceChanges++;
        session.Changed += () => settingsChanges++;

        var error = await session.SetAppearanceAsync("night", animateBackground: false);

        Assert.Null(error);
        Assert.Equal(1, appearanceChanges);
        Assert.Equal(0, settingsChanges);
        var saved = new SettingsStore(SettingsPath).Load();
        Assert.Equal("night", saved.Sky);
        Assert.False(saved.AnimateBackground);
        Assert.Equal(9000, saved.Port);
        Assert.Contains("\"animate_background\": false", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public async Task A_settings_file_that_cannot_be_written_keeps_the_previous_look()
    {
        using var _ = _temp;
        Directory.CreateDirectory(SettingsPath);
        var session = new SettingsSession(new SettingsStore(SettingsPath), new LauncherSettings());
        var appearanceChanges = 0;
        session.AppearanceChanged += () => appearanceChanges++;

        var error = await session.SetAppearanceAsync("day", animateBackground: false);

        Assert.StartsWith("Couldn't save settings:", error);
        Assert.Equal(0, appearanceChanges);
        Assert.Null(session.Current.Sky);
        Assert.Null(session.Current.AnimateBackground);
    }
}
