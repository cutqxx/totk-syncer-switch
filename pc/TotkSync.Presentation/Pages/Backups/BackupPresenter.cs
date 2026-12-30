using TotkSync.Core.Backups;
using TotkSync.Core.Display;
using TotkSync.Core.Sync;

namespace TotkSync.App.Pages.Backups;

public enum RestoreOutcomeKind
{
    Success,
    Informational,
    Warning,
    Error,
}

/// <summary>What the Backups page shows after a Restore.</summary>
public sealed record RestoreOutcome(RestoreOutcomeKind Kind, string Title, string Message);

public static class BackupPresenter
{
    public const string ConfirmTitle = "Restore this backup?";
    public const string ConfirmButton = "Restore";

    public static BackupRowModel ToRow(BackupEntry entry)
    {
        var dateText = DisplayFormat.Date(entry.LocalTime);
        var reasonText = ReasonText(entry.Kind);
        var sizeText = DisplayFormat.Size(entry.Bytes);
        return new BackupRowModel(dateText, reasonText, sizeText, entry.Name, $"{dateText}, {reasonText}, {sizeText}");
    }

    public static string KeepingText(int keepBackups)
    {
        return $"Keeping the {keepBackups} newest backups. Change this in Settings.";
    }

    public static string ConfirmText(BackupRowModel row)
    {
        return $"The PC save will be replaced with the backup from {row.DateText} ({row.ReasonText}). "
               + "The current PC save is backed up first, so you can go back to it.";
    }

    public static RestoreOutcome Outcome(RestoreResult result, BackupRowModel row)
    {
        return result switch
        {
            RestoreResult.Restored restored => new RestoreOutcome(
                RestoreOutcomeKind.Success,
                "Backup restored",
                $"The PC save is now the backup from {row.DateText}. The save it replaced is backed up as {restored.SafetyBackupName}."),
            RestoreResult.Unchanged => new RestoreOutcome(
                RestoreOutcomeKind.Informational, "Nothing to restore", "The PC save already matches this backup."),
            RestoreResult.GameRunning => new RestoreOutcome(
                RestoreOutcomeKind.Warning, "Close TotK first", "TotK is running. Close it, then restore the backup."),
            RestoreResult.Busy => new RestoreOutcome(
                RestoreOutcomeKind.Warning,
                "The Switch is transferring a save",
                "Wait until it finishes, then restore the backup."),
            RestoreResult.NoSave => new RestoreOutcome(
                RestoreOutcomeKind.Warning,
                "No PC save folder",
                "Start TotK on the PC once so it creates its save folder, then restore the backup."),
            RestoreResult.BadBackup bad => Failure($"{Sentence(bad.Reason)}. The PC save was not changed."),
            RestoreResult.Failed failed => Failure($"{Sentence(failed.Reason)}."),
            _ => throw new InvalidOperationException($"Unknown restore result {result}"),
        };
    }

    private static RestoreOutcome Failure(string message) => new(RestoreOutcomeKind.Error, "Couldn't restore the backup", message);

    private static string Sentence(string reason) => reason.Length == 0 ? reason : char.ToUpperInvariant(reason[0]) + reason[1..];

    private static string ReasonText(string kind)
    {
        return kind switch
        {
            BackupName.BeforeSwitchKind => "Before save from Switch",
            BackupName.RecoveredKind => "Recovered after a failed save",
            BackupName.BeforeRestoreKind => "Before restoring a backup",
            _ => kind,
        };
    }
}
