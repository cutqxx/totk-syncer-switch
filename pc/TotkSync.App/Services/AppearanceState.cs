using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using TotkSync.App.Appearance;
using TotkSync.Core.Game;
using TotkSync.Core.Settings;

namespace TotkSync.App.Services;

/// <summary>
/// Which sky the window shows and whether it moves, kept up to date from the settings, the clock (checked every
/// minute for the Auto sky), the game and the window state.
/// </summary>
public sealed partial class AppearanceState : ObservableObject, IDisposable
{
    private static readonly TimeSpan ClockCheck = TimeSpan.FromMinutes(1);

    private readonly SettingsSession _settings;
    private readonly GameWatcher _watcher;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private bool _isWindowVisible = true;

    public AppearanceState(SettingsSession settings, GameWatcher watcher, TimeProvider time, UiThread ui)
    {
        _settings = settings;
        _watcher = watcher;
        _time = time;
        Theme = ResolveTheme();
        IsMotionOn = ResolveMotion();
        settings.AppearanceChanged += () => ui.Post(Refresh);
        watcher.RunningChanged += _ => ui.Post(Refresh);
        _timer = time.CreateTimer(_ => ui.Post(Refresh), null, ClockCheck, ClockCheck);
    }

    [ObservableProperty]
    public partial SkyTheme Theme { get; set; }

    [ObservableProperty]
    public partial bool IsMotionOn { get; set; }

    public void SetWindowVisible(bool isVisible)
    {
        _isWindowVisible = isVisible;
        Refresh();
    }

    public void Refresh()
    {
        Theme = ResolveTheme();
        IsMotionOn = ResolveMotion();
    }

    public void Dispose() => _timer.Dispose();

    private SkyTheme ResolveTheme()
    {
        return SkyChoice.Resolve(_settings.Current.Sky, TimeOnly.FromDateTime(_time.GetLocalNow().DateTime));
    }

    private bool ResolveMotion()
    {
        return BackdropMotion.IsOn(
            _settings.Current.AnimateBackground,
            SystemParameters.ClientAreaAnimation,
            _isWindowVisible,
            _watcher.IsRunning);
    }
}
