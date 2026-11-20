using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TotkSync.App.Appearance;
using TotkSync.App.Services;
using TotkSync.Core.Settings;
using TotkSync.Core.Status;
using TotkSync.Server;

namespace TotkSync.App.Pages.Settings;

public sealed partial class SettingsViewModel : ObservableObject
{
    private const int InvalidNumber = 0;

    private readonly SettingsSession _settings;
    private readonly SaveStatusCache _cache;
    private readonly FolderPicker _picker;
    private readonly ShellOpener _shell;
    private readonly AppDataPaths _paths;
    private readonly ServerHost _server;

    public SettingsViewModel(
        SettingsSession settings,
        SaveStatusCache cache,
        FolderPicker picker,
        ShellOpener shell,
        AppDataPaths paths,
        ServerHost server)
    {
        _settings = settings;
        _cache = cache;
        _picker = picker;
        _shell = shell;
        _paths = paths;
        _server = server;
        GameFolderError = "";
        SaveFolderError = "";
        DataFolderError = "";
        PortError = "";
        PortChangedTitle = "";
        KeepBackupsError = "";
        AppearanceError = "";
        Refresh();
        _settings.Changed += Refresh;
        _cache.Changed += Refresh;
        _settings.AppearanceChanged += RefreshAppearance;
    }

    public IReadOnlyList<SkyOption> SkyOptions => SkyChoice.Options;

    public SkyOption SelectedSky
    {
        get => SkyOptions.First(option => option.Value == SkyChoice.Normalize(_settings.Current.Sky));
        set
        {
            if (value is not null && value.Value != SkyChoice.Normalize(_settings.Current.Sky))
            {
                _ = CommitAppearanceAsync(value.Value, _settings.Current.AnimateBackground);
            }
        }
    }

    public bool AnimateBackground
    {
        get => BackdropMotion.IsWanted(_settings.Current.AnimateBackground, System.Windows.SystemParameters.ClientAreaAnimation);
        set
        {
            if (value != AnimateBackground || _settings.Current.AnimateBackground is null)
            {
                _ = CommitAppearanceAsync(SkyChoice.Normalize(_settings.Current.Sky), value);
            }
        }
    }

    public string AnimateBackgroundDescription =>
        BackdropMotion.Describe(_settings.Current.AnimateBackground, System.Windows.SystemParameters.ClientAreaAnimation);

    [ObservableProperty]
    public partial string AppearanceError { get; set; }

    public string AboutTitle { get; } = $"TotK Save Sync {Version()}";

    public string DataFolderText => $"Data folder: {_paths.Root} (settings, activity log, backups)";

    public string GameFolderText => _settings.Current.GameDir ?? "Not set";

    public string SaveFolderText => DescribeSaveFolder();

    public bool IsSaveFolderCustom => _settings.Current.SaveDir is not null;

    public double PortValue => _settings.Current.Port;

    public double KeepBackupsValue => _settings.Current.KeepBackups;

    [ObservableProperty]
    public partial string GameFolderError { get; set; }

    [ObservableProperty]
    public partial string SaveFolderError { get; set; }

    [ObservableProperty]
    public partial string DataFolderError { get; set; }

    [ObservableProperty]
    public partial string PortError { get; set; }

    [ObservableProperty]
    public partial bool IsPortChangedVisible { get; set; }

    [ObservableProperty]
    public partial string PortChangedTitle { get; set; }

    [ObservableProperty]
    public partial string KeepBackupsError { get; set; }

    public async Task CommitPortAsync(double? value)
    {
        var port = AsInteger(value);
        if (port == _settings.Current.Port)
        {
            PortError = "";
            return;
        }
        PortError = await _settings.SetPortAsync(port) ?? "";
        if (PortError.Length == 0)
        {
            await _server.RestartIfPortChangedAsync();
            PortChangedTitle = $"Port changed to {port}";
            IsPortChangedVisible = true;
        }
    }

    public async Task CommitKeepBackupsAsync(double? value)
    {
        var keepBackups = AsInteger(value);
        KeepBackupsError = keepBackups == _settings.Current.KeepBackups
            ? ""
            : await _settings.SetKeepBackupsAsync(keepBackups) ?? "";
    }

    [RelayCommand]
    private async Task BrowseGameFolderAsync()
    {
        var path = _picker.Pick("Choose your TotK PC folder");
        if (path is not null)
        {
            GameFolderError = await _settings.SetGameDirAsync(path) ?? "";
        }
    }

    [RelayCommand]
    private async Task BrowseSaveFolderAsync()
    {
        var path = _picker.Pick("Choose the PC save folder");
        if (path is not null)
        {
            SaveFolderError = await _settings.SetSaveDirAsync(path) ?? "";
        }
    }

    [RelayCommand]
    private async Task UseAutomaticSaveFolderAsync() => SaveFolderError = await _settings.SetSaveDirAsync(null) ?? "";

    [RelayCommand]
    private async Task OpenDataFolderAsync() => DataFolderError = await _shell.OpenAppDataFolderAsync(_paths) ?? "";

    private async Task CommitAppearanceAsync(string sky, bool? animateBackground)
    {
        AppearanceError = await _settings.SetAppearanceAsync(SkyChoice.ToStored(sky), animateBackground) ?? "";
        RefreshAppearance();
    }

    private void RefreshAppearance()
    {
        OnPropertyChanged(nameof(SelectedSky));
        OnPropertyChanged(nameof(AnimateBackground));
        OnPropertyChanged(nameof(AnimateBackgroundDescription));
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(GameFolderText));
        OnPropertyChanged(nameof(SaveFolderText));
        OnPropertyChanged(nameof(IsSaveFolderCustom));
        OnPropertyChanged(nameof(PortValue));
        OnPropertyChanged(nameof(KeepBackupsValue));
    }

    private string DescribeSaveFolder()
    {
        if (_settings.Current.SaveDir is { } custom)
        {
            return $"Custom: {custom}";
        }
        return _cache.Current is SaveStatus.Found found
            ? $"Automatic: {found.Snapshot.Dir}"
            : "Automatic: not found";
    }

    private static int AsInteger(double? value)
    {
        return value is { } number && number == Math.Floor(number) && Math.Abs(number) < int.MaxValue
            ? (int)number
            : InvalidNumber;
    }

    private static string Version()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version is null ? "" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
