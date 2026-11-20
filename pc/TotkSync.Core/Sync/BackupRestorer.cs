using TotkSync.Core.Backups;
using TotkSync.Core.Game;
using TotkSync.Core.Replace;
using TotkSync.Core.Saves;
using TotkSync.Core.Settings;
using TotkSync.Core.Status;
using TotkSync.Core.Zip;

namespace TotkSync.Core.Sync;

/// <summary>
/// Puts one of the launcher's backups back as the PC save (the Restore button on the Backups page). The same safe path
/// as a save from the Switch: under the transfer gate, never while TotK runs, the current save is backed up first
/// ("before-restore") and the swap goes through the mirror replacer. The sync state is left alone: the PC save now
/// differs from the last sync, so the next save from the Switch asks before overwriting it.
/// </summary>
public sealed class BackupRestorer(
    SettingsSession settings,
    IGameProcess game,
    TransferGate gate,
    SaveStatusCache statusCache,
    BackupStore backups,
    MirrorReplacer replacer,
    PendingRecovery? recovery = null)
{
    public async Task<RestoreResult> RestoreAsync(string backupName)
    {
        if (!gate.TryEnter(out var lease))
        {
            return new RestoreResult.Busy();
        }
        RestoreResult result;
        using (lease)
        {
            result = await Task.Run(() => RestoreHoldingGate(backupName));
        }
        if (result is RestoreResult.Restored or RestoreResult.Failed { IsSaveChanged: true })
        {
            await statusCache.RefreshAsync();
        }
        return result;
    }

    private RestoreResult RestoreHoldingGate(string backupName)
    {
        recovery?.RunHoldingGate();
        if (game.IsRunning())
        {
            return new RestoreResult.GameRunning();
        }
        var lookup = SaveDirLookup.For(settings.Current);
        if (lookup.Dir is null)
        {
            return lookup.HasSeveral ? new RestoreResult.Failed(SaveReceiver.SeveralSaves) : new RestoreResult.NoSave();
        }
        var zip = ReadBackup(backupName, out var bad);
        return zip is null ? bad! : RestoreFrom(lookup.Dir, zip);
    }

    private ValidatedSaveZip? ReadBackup(string backupName, out RestoreResult.BadBackup? bad)
    {
        bad = null;
        byte[]? bytes;
        try
        {
            bytes = backups.Read(backupName);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            bad = new RestoreResult.BadBackup($"couldn't read the backup: {error.Message}");
            return null;
        }
        if (bytes is null)
        {
            bad = new RestoreResult.BadBackup("the backup is no longer in the backups folder");
            return null;
        }
        switch (SaveZipValidator.Validate(bytes))
        {
            case ZipValidation.Valid valid:
                return valid.Zip;
            case ZipValidation.Invalid invalid:
                bad = new RestoreResult.BadBackup($"the backup is damaged: {invalid.Reason}");
                return null;
            case var other:
                throw new InvalidOperationException($"Unknown validation result {other}");
        }
    }

    private RestoreResult RestoreFrom(string saveDir, ValidatedSaveZip zip)
    {
        try
        {
            if (Fingerprint.OfDirectory(saveDir) == Fingerprint.OfZip(zip))
            {
                return new RestoreResult.Unchanged();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new RestoreResult.Failed($"couldn't read the PC save, it was not changed: {error.Message}");
        }
        BackupFile safety;
        try
        {
            safety = backups.CreateBeforeRestore(saveDir);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return new RestoreResult.Failed($"backup failed, PC save not changed: {error.Message}");
        }
        return Replace(saveDir, zip, safety);
    }

    private RestoreResult Replace(string saveDir, ValidatedSaveZip zip, BackupFile safety)
    {
        try
        {
            return replacer.Replace(saveDir, zip) switch
            {
                ReplaceResult.Replaced => new RestoreResult.Restored(safety.Name),
                ReplaceResult.GameRunning => new RestoreResult.GameRunning(),
                ReplaceResult.Failed failed => new RestoreResult.Failed($"{failed.Reason}; the previous save is in {safety.Name}"),
                var other => throw new InvalidOperationException($"Unknown replace result {other}"),
            };
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return new RestoreResult.Failed(
                $"couldn't replace the PC save, the previous save is in {safety.Name}: {error.Message}",
                IsSaveChanged: true);
        }
    }
}
