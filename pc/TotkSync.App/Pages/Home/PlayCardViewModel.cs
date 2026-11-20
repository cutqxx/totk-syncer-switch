using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TotkSync.App.Services;
using TotkSync.Core.Game;
using TotkSync.Core.Recomp;
using TotkSync.Core.Settings;
using TotkSync.Core.Status;

namespace TotkSync.App.Pages.Home;

public sealed partial class PlayCardViewModel : ObservableObject
{
    private readonly GameLauncher _launcher;
    private readonly GameWatcher _watcher;
    private readonly SettingsSession _settings;
    private readonly SaveStatusCache _cache;
    private readonly RecompUpdater _updater;
    private readonly UiThread _ui;
    private readonly AppearanceState _appearance;

    public PlayCardViewModel(
        GameLauncher launcher,
        GameWatcher watcher,
        SettingsSession settings,
        SaveStatusCache cache,
        RecompUpdater updater,
        UiThread ui,
        AppearanceState appearance)
    {
        _appearance = appearance;
        _launcher = launcher;
        _watcher = watcher;
        _settings = settings;
        _cache = cache;
        _updater = updater;
        _ui = ui;
        Card = Present();
        Update = PresentUpdate();
        LaunchError = "";
        IsGameRunning = watcher.IsRunning;
        _cache.Changed += () => _ui.Post(Refresh);
        _settings.Changed += () => _ui.Post(() => OnPropertyChanged(nameof(GameDir)));
        _launcher.PhaseChanged += _ => _ui.Post(Refresh);
        _watcher.RunningChanged += OnRunningChanged;
        _watcher.PcSaveHasNewProgress += () => _ui.Post(() => HasNewProgress = true);
        _appearance.PropertyChanged += (_, _) => OnPropertyChanged(nameof(IsHaloOn));
        _updater.Changed += () => _ui.Post(() =>
        {
            Update = PresentUpdate();
            Refresh();
        });
    }

    public string NewProgressMessage => GameMessages.PcSaveHasNewProgress;

    public string GameDir => _settings.Current.GameDir ?? "";

    /// <summary>The breathing ring around Play: only while Play can be pressed and the sky moves.</summary>
    public bool IsHaloOn => Card.IsEnabled && _appearance.IsMotionOn;

    /// <summary>Play glows in the accent colour while it can be pressed.</summary>
    public double GlowOpacity => Card.IsEnabled ? 0.55 : 0;

    partial void OnCardChanged(PlayCardModel value)
    {
        OnPropertyChanged(nameof(IsHaloOn));
        OnPropertyChanged(nameof(GlowOpacity));
    }

    [ObservableProperty]
    public partial PlayCardModel Card { get; set; }

    [ObservableProperty]
    public partial UpdateButtonModel Update { get; set; }

    [ObservableProperty]
    public partial bool IsGameRunning { get; set; }

    [ObservableProperty]
    public partial bool HasNewProgress { get; set; }

    [ObservableProperty]
    public partial string LaunchError { get; set; }

    public bool HasLaunchError
    {
        get => LaunchError.Length > 0;
        set
        {
            if (!value)
            {
                LaunchError = "";
            }
        }
    }

    [RelayCommand]
    private async Task PlayAsync()
    {
        LaunchError = "";
        var result = await _launcher.PlayAsync(GameDir, CancellationToken.None);
        if (result is LaunchResult.Failed failed)
        {
            LaunchError = failed.Reason;
        }
        await _watcher.TickAsync(CancellationToken.None);
    }

    [RelayCommand]
    private Task UpdateRecompAsync() => _updater.UpdateAsync();

    [RelayCommand]
    private void CancelUpdate() => _updater.Cancel();

    partial void OnLaunchErrorChanged(string value) => OnPropertyChanged(nameof(HasLaunchError));

    private UpdateButtonModel PresentUpdate() => UpdateButtonPresenter.From(_updater.Status, _updater.LastError);

    private void OnRunningChanged(bool isRunning)
    {
        _ui.Post(() =>
        {
            IsGameRunning = isRunning;
            HasNewProgress &= !isRunning;
            Refresh();
        });
    }

    private void Refresh() => Card = Present();

    private PlayCardModel Present()
    {
        var status = _cache.Current;
        var isConfigured = status is not null and not SaveStatus.NotConfigured;
        var inputs = new PlayInputs(isConfigured, status is SaveStatus.NotFound, _watcher.IsRunning, _launcher.Phase, _updater.IsInstallerRunning);
        return PlayCardPresenter.From(inputs);
    }
}
