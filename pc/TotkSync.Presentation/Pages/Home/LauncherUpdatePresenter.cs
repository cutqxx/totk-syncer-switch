using System.Globalization;
using TotkSync.Core.LauncherUpdate;

namespace TotkSync.App.Pages.Home;

/// <summary>The launcher update card on the Home page and the line in Settings, About.</summary>
public sealed record LauncherUpdateModel(
    string Title,
    bool IsCardVisible,
    bool CanUpdate,
    bool IsDownloading,
    double Percent,
    string ProgressText,
    string Error,
    string AboutText,
    bool CanCheck);

public static class LauncherUpdatePresenter
{
    public static LauncherUpdateModel From(LauncherUpdateStatus status, string lastError)
    {
        return status switch
        {
            LauncherUpdateStatus.Checking => Hidden("Checking for updates…", canCheck: false),
            LauncherUpdateStatus.UpToDate => Hidden("Up to date"),
            LauncherUpdateStatus.CheckFailed failed => Hidden($"Couldn't check for updates: {failed.Reason}"),
            LauncherUpdateStatus.Skipped skipped => Hidden(
                $"Version {skipped.Release.Version} didn't open on this PC. Waiting for the next release."),
            LauncherUpdateStatus.Available available => new LauncherUpdateModel(
                $"Launcher update {available.Release.Version} is available",
                IsCardVisible: true,
                CanUpdate: true,
                IsDownloading: false,
                Percent: 0,
                ProgressText: "",
                lastError,
                $"Version {available.Release.Version} is available on the Home page",
                CanCheck: true),
            LauncherUpdateStatus.Downloading downloading => Downloading(downloading),
            LauncherUpdateStatus.ReadyToRestart ready => new LauncherUpdateModel(
                $"Restarting to install {ready.Release.Version}…",
                IsCardVisible: true,
                CanUpdate: false,
                IsDownloading: false,
                Percent: 100,
                ProgressText: "",
                Error: "",
                $"Restarting to install {ready.Release.Version}…",
                CanCheck: false),
            _ => throw new InvalidOperationException($"Unknown launcher update status {status}"),
        };
    }

    private static LauncherUpdateModel Hidden(string aboutText, bool canCheck = true) =>
        new("", IsCardVisible: false, CanUpdate: false, IsDownloading: false, Percent: 0, ProgressText: "", Error: "", aboutText, canCheck);

    private static LauncherUpdateModel Downloading(LauncherUpdateStatus.Downloading downloading)
    {
        var release = downloading.Release;
        var percent = Math.Min(100, downloading.Received * 100 / release.Size);
        var title = $"Downloading launcher update {release.Version}";
        return new LauncherUpdateModel(
            title,
            IsCardVisible: true,
            CanUpdate: false,
            IsDownloading: true,
            percent,
            $"{percent}% ({Megabytes(downloading.Received)} of {Megabytes(release.Size)} MB)",
            Error: "",
            $"{title}…",
            CanCheck: false);
    }

    private static string Megabytes(long bytes) => (bytes / (1024.0 * 1024.0)).ToString("0", CultureInfo.InvariantCulture);
}
