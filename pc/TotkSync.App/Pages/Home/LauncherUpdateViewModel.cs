using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TotkSync.App.Services;
using TotkSync.Core.LauncherUpdate;

namespace TotkSync.App.Pages.Home;

/// <summary>Shared by the Home page (the update card) and Settings (the About section).</summary>
public sealed partial class LauncherUpdateViewModel : ObservableObject
{
    private readonly LauncherUpdater _updater;
    private readonly AppCloser _closer;
    private readonly ShellOpener _shell;

    public LauncherUpdateViewModel(LauncherUpdater updater, LauncherUpdateStore store, AppCloser closer, ShellOpener shell, UiThread ui)
    {
        _updater = updater;
        _closer = closer;
        _shell = shell;
        Notice = store.TakeNotice();
        IsNoticeOpen = Notice.Length > 0;
        Model = Present();
        _updater.Changed += () => ui.Post(() => Model = Present());
    }

    /// <summary>What went wrong with the last update; shown once.</summary>
    public string Notice { get; }

    [ObservableProperty]
    public partial bool IsNoticeOpen { get; set; }

    [ObservableProperty]
    public partial LauncherUpdateModel Model { get; set; }

    /// <summary>Downloads, then closes the launcher the usual way (a Switch transfer finishes first); App.OnExit hands over.</summary>
    [RelayCommand]
    private async Task UpdateAsync()
    {
        await _updater.UpdateAsync();
        if (_updater.Status is LauncherUpdateStatus.ReadyToRestart)
        {
            _closer.Close();
        }
    }

    [RelayCommand]
    private void Cancel() => _updater.Cancel();

    [RelayCommand]
    private Task CheckAsync() => _updater.CheckAsync();

    [RelayCommand]
    private void ShowWhatsNew()
    {
        if (_updater.Status is LauncherUpdateStatus.Available available)
        {
            _shell.OpenWebPage(available.Release.PageUrl);
        }
    }

    private LauncherUpdateModel Present() => LauncherUpdatePresenter.From(_updater.Status, _updater.LastError);
}
