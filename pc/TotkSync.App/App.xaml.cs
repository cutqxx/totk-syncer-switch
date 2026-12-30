using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using TotkSync.App.Pages.Activity;
using TotkSync.App.Services;
using TotkSync.Core.Backups;
using TotkSync.Core.Game;
using TotkSync.Core.LauncherUpdate;
using TotkSync.Core.Replace;
using TotkSync.Core.Saves;
using TotkSync.Core.Settings;
using TotkSync.Core.Status;
using TotkSync.Server;
using Wpf.Ui.Appearance;

namespace TotkSync.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private bool _hadUnhandledError;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplyLook();
        var paths = AppDataPaths.ForCurrentUser();
        var settings = await TryLoadSettingsAsync(paths);
        if (settings is null)
        {
            Shutdown(1);
            return;
        }
        _services = Composition.Build(paths, settings);
        if (!await OpenWindowAsync(_services, LauncherArguments.IsFirstStartAfterUpdate(e.Args)))
        {
            Shutdown(1);
            return;
        }
        await StartAsync(_services);
    }

    /// <summary>
    /// The launcher is always dark with its own accent: the sky behind the pages is made for it, and the
    /// glass cards keep light text readable over every sky.
    /// </summary>
    private void ApplyLook()
    {
        ApplicationThemeManager.Apply(ApplicationTheme.Dark, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);
        var accent = (System.Windows.Media.Color)Resources["TotkAccentColor"];
        // Set every shade: given one colour, WPF-UI lightens it for dark mode and Play turns pale mint.
        ApplicationAccentColorManager.Apply(
            systemAccent: accent,
            primaryAccent: System.Windows.Media.Color.FromRgb(0x3F, 0xC9, 0xA5),
            secondaryAccent: accent,
            tertiaryAccent: System.Windows.Media.Color.FromRgb(0x8C, 0xF0, 0xD6));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        var ready = _services?.GetRequiredService<LauncherUpdater>().Status as LauncherUpdateStatus.ReadyToRestart;
        var handover = _services?.GetRequiredService<LauncherHandover>();
        _services?.Dispose();
        base.OnExit(e);
        if (ready is not null)
        {
            handover!.Start(ready, Environment.ProcessPath!, Environment.ProcessId);
        }
    }

    /// <summary>
    /// On the first start after an update the swap helper waits for the started marker. An error while the window
    /// opens means a broken release: the launcher then quits before the server runs, and the helper rolls it back.
    /// </summary>
    private async Task<bool> OpenWindowAsync(IServiceProvider services, bool isFirstStartAfterUpdate)
    {
        await services.GetRequiredService<PendingRecovery>().EnsureAsync(CancellationToken.None);
        services.GetRequiredService<MainWindow>().Show();
        if (!isFirstStartAfterUpdate)
        {
            return true;
        }
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        if (_hadUnhandledError)
        {
            return false;
        }
        var store = services.GetRequiredService<LauncherUpdateStore>();
        Directory.CreateDirectory(store.Dir);
        await File.WriteAllTextAsync(store.StartedMarker, AppVersion.Informational);
        return true;
    }

    private static async Task StartAsync(IServiceProvider services)
    {
        var activityLoad = services.GetRequiredService<ActivityViewModel>().InitializeAsync();
        await services.GetRequiredService<SaveStatusCache>().RefreshAsync();
        await services.GetRequiredService<ServerHost>().StartAsync();
        _ = services.GetRequiredService<GameWatcher>().Start();
        services.GetRequiredService<TotkSync.Core.Recomp.RecompUpdater>().Start();
        services.GetRequiredService<LauncherUpdater>().Start();
        await activityLoad;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _hadUnhandledError = true;
        UnhandledErrorReporter.Report(AppDataPaths.ForCurrentUser(), e.Exception);
        e.Handled = true;
    }

    private static async Task<LauncherSettings?> TryLoadSettingsAsync(AppDataPaths paths)
    {
        try
        {
            return await Task.Run(() => LoadSettingsWithToken(paths));
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException or InvalidSettingsException)
        {
            MessageBox.Show(
                $"Couldn't use {paths.SettingsFile}.\n{error.Message}\nFix or delete the file and start TotK Save Sync again.",
                "TotK Save Sync",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return null;
        }
    }

    private static LauncherSettings LoadSettingsWithToken(AppDataPaths paths)
    {
        var store = new SettingsStore(paths.SettingsFile);
        return store.EnsureToken(store.Load());
    }
}
