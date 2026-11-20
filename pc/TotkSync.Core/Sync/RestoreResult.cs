namespace TotkSync.Core.Sync;

public abstract record RestoreResult
{
    private RestoreResult()
    {
    }

    /// <param name="SafetyBackupName">The backup of the save that was replaced.</param>
    public sealed record Restored(string SafetyBackupName) : RestoreResult;

    /// <summary>The PC save already equals the backup: nothing was backed up or replaced.</summary>
    public sealed record Unchanged : RestoreResult;

    public sealed record GameRunning : RestoreResult;

    /// <summary>The Switch is sending or receiving a save right now.</summary>
    public sealed record Busy : RestoreResult;

    public sealed record NoSave : RestoreResult;

    /// <summary>The backup file is gone or is not a valid save ZIP; the PC save was not changed.</summary>
    public sealed record BadBackup(string Reason) : RestoreResult;

    public sealed record Failed(string Reason, bool IsSaveChanged = false) : RestoreResult;
}
