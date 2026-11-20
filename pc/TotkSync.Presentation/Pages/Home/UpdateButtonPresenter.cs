using System.Globalization;
using TotkSync.Core.Recomp;

namespace TotkSync.App.Pages.Home;

/// <summary>The recomp update button under Play, its progress row and the error of the last attempt.</summary>
public sealed record UpdateButtonModel(
    string Label,
    bool IsEnabled,
    string ToolTip,
    bool IsProgressVisible,
    double Percent,
    string ProgressText,
    string Error)
{
    public bool HasError => Error.Length > 0;

    public bool HasToolTip => ToolTip.Length > 0;
}

/// <summary>The question before an update: the launcher downloads, then closes and opens the installer.</summary>
public sealed record UpdateConfirmation(string Title, string Text, string Button);

public static class UpdateButtonPresenter
{
    public static UpdateConfirmation? Confirmation(UpdateStatus status)
    {
        return status is UpdateStatus.Available available
            ? new UpdateConfirmation(
                $"Update the TotK PC port to {available.Release.Version}?",
                $"TotK Save Sync downloads the update ({Megabytes(available.Release.Size)} MB), then closes and opens "
                + "the TotK installer, so the installer can change files in the game folder.\n\n"
                + "Start TotK Save Sync again when the installation is done.",
                "Download and install")
            : null;
    }

    public static UpdateButtonModel From(UpdateStatus status, string lastError)
    {
        return status switch
        {
            UpdateStatus.Checking => Idle("Checking for updates…", isEnabled: false, "", lastError),
            UpdateStatus.Available available => Idle(
                $"Update to {available.Release.Version}",
                isEnabled: true,
                $"Installed: {available.Installed}. Download: {Megabytes(available.Release.Size)} MB.",
                lastError),
            UpdateStatus.UpToDate upToDate => Idle($"Up to date ({upToDate.Installed})", isEnabled: false, "", ""),
            UpdateStatus.CheckFailed failed => Idle("Couldn't check for updates", isEnabled: false, Sentence(failed.Reason), ""),
            UpdateStatus.InstalledUnknown => Idle(
                "Update unavailable",
                isEnabled: false,
                "The installed version is unknown: the game folder has no readable totk-install.json.",
                ""),
            UpdateStatus.Downloading downloading => Downloading(downloading),
            UpdateStatus.Preparing => Idle("Preparing the installer…", isEnabled: false, "Checking the download and unpacking it.", ""),
            UpdateStatus.InstallerRunning running => Idle(
                "Installer is running",
                isEnabled: false,
                $"Finish the {running.Release.Version} installer; the button checks again when it closes.",
                ""),
            _ => throw new InvalidOperationException($"Unknown update status {status}"),
        };
    }

    private static UpdateButtonModel Idle(string label, bool isEnabled, string toolTip, string error)
    {
        return new UpdateButtonModel(label, isEnabled, toolTip, IsProgressVisible: false, Percent: 0, ProgressText: "", error);
    }

    private static UpdateButtonModel Downloading(UpdateStatus.Downloading downloading)
    {
        var percent = downloading.Total > 0 ? Math.Min(100, downloading.Received * 100 / downloading.Total) : 0;
        var text = $"{percent}% ({Megabytes(downloading.Received)} of {Megabytes(downloading.Total)} MB)";
        return new UpdateButtonModel($"Downloading… {percent}%", false, "", IsProgressVisible: true, percent, text, "");
    }

    private static string Megabytes(long bytes) => (bytes / (1024.0 * 1024.0)).ToString("0", CultureInfo.InvariantCulture);

    private static string Sentence(string reason) => reason.Length == 0 ? reason : char.ToUpperInvariant(reason[0]) + reason[1..] + ".";
}
