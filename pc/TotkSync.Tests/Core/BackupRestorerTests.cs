using TotkSync.Core.Backups;
using TotkSync.Core.Saves;
using TotkSync.Core.Status;
using TotkSync.Core.Sync;
using TotkSync.Core.Zip;
using TotkSync.Tests.Support;

namespace TotkSync.Tests.Core;

public sealed class BackupRestorerTests : IAsyncLifetime
{
    private const string SafetyBackupName = "pc-20261107-103015-before-restore.zip";

    private ReceiverRig _rig = null!;
    private string _backupName = null!;
    private string _backupFingerprint = null!;

    /// <summary>A backup of the save as it was, then a later save on the PC that the restore must replace.</summary>
    public async Task InitializeAsync()
    {
        _rig = await ReceiverRig.CreateAsync();
        _backupFingerprint = Fingerprint.OfDirectory(_rig.SaveDir);
        _backupName = _rig.Backups.CreateBeforeSwitch(_rig.SaveDir).Name;
        SaveTreeBuilder.WriteFile(_rig.SaveDir, "slot_00/progress.sav", "progress made after the backup");
        SaveTreeBuilder.WriteFile(_rig.SaveDir, "slot_04/new-on-pc.sav", "a file the backup does not have");
        await _rig.Cache.RefreshAsync();
    }

    public Task DisposeAsync()
    {
        _rig.Dispose();
        return Task.CompletedTask;
    }

    private Task<RestoreResult> RestoreAsync(string? name = null) => _rig.Restorer.RestoreAsync(name ?? _backupName);

    private string[] BackupNames() => Directory.GetFiles(_rig.BackupsDir).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToArray();

    private ValidatedSaveZip BackupZip(string name)
    {
        return ZipBuilder.Unwrap(SaveZipValidator.Validate(File.ReadAllBytes(Path.Combine(_rig.BackupsDir, name))));
    }

    [Fact]
    public async Task Restore_puts_the_backup_back_as_the_pc_save()
    {
        var before = SaveInvariants.Capture(_rig);

        var result = await RestoreAsync();

        Assert.Equal(SafetyBackupName, Assert.IsType<RestoreResult.Restored>(result).SafetyBackupName);
        SaveInvariants.AssertSaveIsExactlyTheZip(_rig, before, BackupZip(_backupName));
        Assert.Equal(_backupFingerprint, Fingerprint.OfDirectory(_rig.SaveDir));
        Assert.False(File.Exists(Path.Combine(_rig.SaveDir, "slot_04", "new-on-pc.sav")));
    }

    [Fact]
    public async Task The_save_being_replaced_is_backed_up_first_and_the_restored_backup_stays()
    {
        var replacedFingerprint = Fingerprint.OfDirectory(_rig.SaveDir);

        await RestoreAsync();

        Assert.Equal([SafetyBackupName, _backupName], BackupNames()); // sorted: before-restore < before-switch
        Assert.Equal(replacedFingerprint, Fingerprint.OfZip(BackupZip(SafetyBackupName)));
        Assert.Equal(_backupFingerprint, Fingerprint.OfZip(BackupZip(_backupName)));
    }

    [Fact]
    public async Task The_status_shows_the_restored_save_and_the_sync_state_is_left_alone()
    {
        var lastSync = new LastSync(Fingerprint.OfDirectory(_rig.SaveDir), ReceiverRig.FakeNow, SyncDirection.SwitchToPc);
        _rig.SyncState.Save(lastSync);

        await RestoreAsync();

        Assert.Equal(_backupFingerprint, Assert.IsType<SaveStatus.Found>(_rig.Cache.Current).Snapshot.Fingerprint);
        Assert.Equal(lastSync, _rig.SyncState.Load());
    }

    [Fact]
    public async Task After_a_restore_a_save_from_the_switch_asks_before_overwriting_it()
    {
        _rig.SyncState.Save(new LastSync(Fingerprint.OfDirectory(_rig.SaveDir), ReceiverRig.FakeNow, SyncDirection.SwitchToPc));
        await RestoreAsync();
        var zip = ZipBuilder.ContractZip("valid-save-tree.zip");

        var push = await _rig.Receiver.ReceiveAsync(
            new PushRequest(zip.Length, _ => Task.FromResult(zip), IsForced: false), CancellationToken.None);

        Assert.IsType<ReceiveResult.Conflict>(push);
    }

    [Fact]
    public async Task Restore_while_totk_runs_changes_nothing_and_makes_no_backup()
    {
        var before = SaveInvariants.Capture(_rig);
        _rig.Game.Running = true;

        var result = await RestoreAsync();

        Assert.IsType<RestoreResult.GameRunning>(result);
        SaveInvariants.AssertSaveIsUntouched(_rig, before);
        Assert.Equal([_backupName], BackupNames());
    }

    [Fact]
    public async Task Restore_while_the_switch_transfers_a_save_is_busy_and_changes_nothing()
    {
        var before = SaveInvariants.Capture(_rig);
        Assert.True(_rig.Gate.TryEnter(out var lease));
        RestoreResult result;
        using (lease)
        {
            result = await RestoreAsync();
        }

        Assert.IsType<RestoreResult.Busy>(result);
        SaveInvariants.AssertSaveIsUntouched(_rig, before);
        Assert.Equal([_backupName], BackupNames());
    }

    [Fact]
    public async Task Restoring_the_save_the_pc_already_has_changes_nothing_and_makes_no_backup()
    {
        await RestoreAsync();
        var before = SaveInvariants.Capture(_rig);

        var again = await RestoreAsync();

        Assert.IsType<RestoreResult.Unchanged>(again);
        SaveInvariants.AssertSaveIsUntouched(_rig, before);
        Assert.Equal([SafetyBackupName, _backupName], BackupNames()); // sorted: before-restore < before-switch
    }

    [Fact]
    public async Task A_damaged_backup_is_refused_before_anything_changes()
    {
        File.WriteAllText(Path.Combine(_rig.BackupsDir, "pc-20261101-090000-recovered.zip"), "not a zip");
        var before = SaveInvariants.Capture(_rig);

        var result = await RestoreAsync("pc-20261101-090000-recovered.zip");

        Assert.StartsWith("the backup is damaged: ", Assert.IsType<RestoreResult.BadBackup>(result).Reason);
        SaveInvariants.AssertSaveIsUntouched(_rig, before);
        Assert.DoesNotContain(BackupNames(), name => name.Contains("before-restore", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("pc-20261101-090000-before-switch.zip")]
    [InlineData("../settings.json")]
    [InlineData("..\\backups\\x.zip")]
    [InlineData("")]
    public async Task A_missing_backup_or_a_name_outside_the_backups_folder_is_refused(string name)
    {
        var before = SaveInvariants.Capture(_rig);

        var result = await RestoreAsync(name);

        Assert.Equal("the backup is no longer in the backups folder", Assert.IsType<RestoreResult.BadBackup>(result).Reason);
        SaveInvariants.AssertSaveIsUntouched(_rig, before);
    }

    [Fact]
    public async Task When_the_safety_backup_fails_the_pc_save_is_not_changed()
    {
        var before = SaveInvariants.Capture(_rig);
        _rig.Ops.FailWhenPath(FileOp.WriteFile, path => path.Contains("before-restore", StringComparison.Ordinal));

        var result = await RestoreAsync();

        Assert.StartsWith("backup failed, PC save not changed: ", Assert.IsType<RestoreResult.Failed>(result).Reason);
        SaveInvariants.AssertSaveIsUntouched(_rig, before);
        Assert.Equal([_backupName], BackupNames());
    }

    [Fact]
    public async Task Without_a_pc_save_folder_there_is_nothing_to_restore_into()
    {
        Directory.Delete(_rig.SaveDir, recursive: true);

        var result = await RestoreAsync();

        Assert.IsType<RestoreResult.NoSave>(result);
    }
}
