using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TotkSync.App.Services;
using TotkSync.Core.Backups;
using TotkSync.Core.Settings;
using TotkSync.Core.Status;
using TotkSync.Core.Sync;
using Wpf.Ui;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace TotkSync.App.Pages.Backups;

public sealed partial class BackupsViewModel : ObservableObject
{
    private readonly BackupStore _store;
    private readonly BackupRestorer _restorer;
    private readonly IContentDialogService _dialogs;
    private readonly Toast _toast;
    private readonly SettingsSession _settings;
    private readonly AppDataPaths _paths;
    private readonly ShellOpener _shell;
    private readonly UiThread _ui;

    public BackupsViewModel(
        BackupStore store,
        BackupRestorer restorer,
        IContentDialogService dialogs,
        Toast toast,
        SettingsSession settings,
        AppDataPaths paths,
        ShellOpener shell,
        SaveStatusCache cache,
        UiThread ui)
    {
        _store = store;
        _restorer = restorer;
        _dialogs = dialogs;
        _toast = toast;
        _settings = settings;
        _paths = paths;
        _shell = shell;
        _ui = ui;
        Rows = [];
        Rows.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(IsEmpty));
        };
        ListError = "";
        OpenFolderError = "";
        RestoreTitle = "";
        RestoreMessage = "";
        KeepingText = BackupPresenter.KeepingText(settings.Current.KeepBackups);
        cache.Changed += () => _ui.Post(() => _ = RefreshAsync());
        settings.Changed += () => _ui.Post(() => KeepingText = BackupPresenter.KeepingText(_settings.Current.KeepBackups));
    }

    public ObservableCollection<BackupRowModel> Rows { get; }

    public string FolderText => _paths.BackupsDir;

    public bool IsEmpty => !IsLoading && !HasListError && Rows.Count == 0;

    public bool HasRows => Rows.Count > 0;

    public bool HasOpenFolderError => OpenFolderError.Length > 0;

    public bool HasListError => ListError.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(HasListError))]
    public partial string ListError { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenFolderError))]
    public partial string OpenFolderError { get; set; }

    [ObservableProperty]
    public partial string KeepingText { get; set; }

    [ObservableProperty]
    public partial bool IsRestoreOutcomeOpen { get; set; }

    [ObservableProperty]
    public partial string RestoreTitle { get; set; }

    [ObservableProperty]
    public partial string RestoreMessage { get; set; }

    [ObservableProperty]
    public partial InfoBarSeverity RestoreSeverity { get; set; }

    public async Task RefreshAsync()
    {
        IsLoading = true;
        try
        {
            var entries = await Task.Run(_store.List);
            Rows.Clear();
            entries.Select(BackupPresenter.ToRow).ToList().ForEach(Rows.Add);
            ListError = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ListError = $"Couldn't read the backups folder: {error.Message}";
        }
        IsLoading = false;
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        OpenFolderError = await _shell.OpenFolderAsync(_paths.BackupsDir) ?? "";
    }

    /// <summary>One restore at a time: the command stays disabled until the running one ends.</summary>
    [RelayCommand]
    private async Task RestoreAsync(BackupRowModel? row)
    {
        if (row is null || !await ConfirmAsync(row))
        {
            return;
        }
        IsRestoreOutcomeOpen = false;
        var outcome = BackupPresenter.Outcome(await _restorer.RestoreAsync(row.FileName), row);
        RestoreTitle = outcome.Title;
        RestoreMessage = outcome.Message;
        RestoreSeverity = SeverityOf(outcome.Kind);
        IsRestoreOutcomeOpen = true;
        if (outcome.Kind == RestoreOutcomeKind.Success)
        {
            _toast.Show(outcome.Title);
        }
        await RefreshAsync();
    }

    private async Task<bool> ConfirmAsync(BackupRowModel row)
    {
        var answer = await _dialogs.ShowSimpleDialogAsync(new SimpleContentDialogCreateOptions
        {
            Title = BackupPresenter.ConfirmTitle,
            Content = BackupPresenter.ConfirmText(row),
            PrimaryButtonText = BackupPresenter.ConfirmButton,
            CloseButtonText = "Cancel",
        });
        return answer == ContentDialogResult.Primary;
    }

    private static InfoBarSeverity SeverityOf(RestoreOutcomeKind kind)
    {
        return kind switch
        {
            RestoreOutcomeKind.Success => InfoBarSeverity.Success,
            RestoreOutcomeKind.Informational => InfoBarSeverity.Informational,
            RestoreOutcomeKind.Warning => InfoBarSeverity.Warning,
            _ => InfoBarSeverity.Error,
        };
    }
}
