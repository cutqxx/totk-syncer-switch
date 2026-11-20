namespace TotkSync.App.Appearance;

/// <summary>The three skies the launcher can draw behind its pages.</summary>
public enum SkyTheme
{
    Day,
    Sunset,
    Night,
}

/// <summary>One entry of the Sky list on the Settings page.</summary>
public sealed record SkyOption(string Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The sky setting as stored in settings.json ("auto", "day", "sunset", "night") and the sky it shows now.
/// Auto follows the local clock: sunset light from 05:00 to 07:00 and 17:00 to 21:00, day between, night after.
/// </summary>
public static class SkyChoice
{
    public const string Auto = "auto";
    public const string Day = "day";
    public const string Sunset = "sunset";
    public const string Night = "night";

    public static IReadOnlyList<SkyOption> Options { get; } =
    [
        new(Auto, "Auto (follows the clock)"),
        new(Day, "Day"),
        new(Sunset, "Sunset"),
        new(Night, "Night"),
    ];

    /// <summary>A stored value as one of the four choices; a missing or unknown value is <see cref="Auto"/>.</summary>
    public static string Normalize(string? stored)
    {
        var value = stored?.Trim().ToLowerInvariant();
        return value is Day or Sunset or Night ? value : Auto;
    }

    /// <summary>What goes into settings.json for a choice: Auto is stored as no value.</summary>
    public static string? ToStored(string choice)
    {
        var value = Normalize(choice);
        return value == Auto ? null : value;
    }

    public static SkyTheme Resolve(string? stored, TimeOnly now)
    {
        return Normalize(stored) switch
        {
            Day => SkyTheme.Day,
            Sunset => SkyTheme.Sunset,
            Night => SkyTheme.Night,
            _ => ThemeAt(now),
        };
    }

    public static SkyTheme ThemeAt(TimeOnly now)
    {
        return now.Hour switch
        {
            >= 7 and < 17 => SkyTheme.Day,
            >= 5 and < 7 or >= 17 and < 21 => SkyTheme.Sunset,
            _ => SkyTheme.Night,
        };
    }
}

/// <summary>
/// When the sky moves. The launcher's own switch decides; until the user flips it, it follows the Windows
/// animation effects setting. Either way the sky holds still while TotK runs (the game gets the whole
/// machine) and while the window is minimized.
/// </summary>
public static class BackdropMotion
{
    public const string FollowsWindowsOff =
        "Off because Windows animation effects are off. Turn it on to animate the sky anyway.";

    public const string Normal =
        "Clouds, islands and light move. They hold still while TotK runs and while the window is minimized.";

    public static bool IsWanted(bool? setting, bool windowsAnimationsOn) => setting ?? windowsAnimationsOn;

    public static bool IsOn(bool? setting, bool windowsAnimationsOn, bool windowVisible, bool gameRunning)
    {
        return IsWanted(setting, windowsAnimationsOn) && windowVisible && !gameRunning;
    }

    public static string Describe(bool? setting, bool windowsAnimationsOn)
    {
        return setting is null && !windowsAnimationsOn ? FollowsWindowsOff : Normal;
    }
}
