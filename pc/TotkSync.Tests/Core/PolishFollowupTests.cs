using Microsoft.Extensions.Time.Testing;
using TotkSync.Core.Game;
using TotkSync.Core.Replace;
using TotkSync.Core.Settings;
using TotkSync.Core.Status;
using TotkSync.Core.Sync;
using TotkSync.Tests.Support;

namespace TotkSync.Tests.Core;

/// <summary>The Phase 1 review follow-ups closed in Phase 3 (docs/specs/totk-sync-lan-followups.md).</summary>
public sealed class PolishFollowupTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeGameProcess _game = new();
    private readonly TransferGate _gate = new();

    public void Dispose() => _temp.Dispose();

    // --- what the main window says after the leftover recovery -------------------------------------------------

    [Fact]
    public void A_recovery_with_nothing_to_do_shows_nothing()
    {
        Assert.Null(RecoveryNotice.From([]));
    }

    [Fact]
    public void A_recovery_that_restored_everything_is_an_information()
    {
        var notice = RecoveryNotice.From(["Restored the previous save from A.totksync-old."])!;

        Assert.False(notice.NeedsAttention);
        Assert.Equal("Cleaned up an interrupted save transfer", notice.Title);
        Assert.Equal("Restored the previous save from A.totksync-old. Details are in error.log.", notice.Message);
    }

    [Theory]
    [InlineData("Couldn't recover A.totksync-new, it was left as is: access denied")]
    [InlineData("Kept the unverified save at A: no verified backup of it (disk full)")]
    public void A_recovery_that_left_something_needs_attention(string problem)
    {
        var notice = RecoveryNotice.From(["Restored the previous save from X.", problem])!;

        Assert.True(notice.NeedsAttention);
        Assert.Equal("Couldn't fully clean up an interrupted save transfer", notice.Title);
        Assert.Contains(problem, notice.Message, StringComparison.Ordinal);
    }

    // --- PendingRecovery: remembers its notes and runs again for a new folder ------------------------------------

    [Fact]
    public async Task The_notes_of_a_run_are_kept_and_announced()
    {
        var announced = new List<IReadOnlyList<string>>();
        var recovery = new PendingRecovery(_game, _gate, () => ["Restored the previous save from X."], _ => { });
        recovery.Reported += announced.Add;

        await recovery.EnsureAsync(CancellationToken.None);

        Assert.Equal(["Restored the previous save from X."], recovery.LastNotes);
        Assert.Single(announced);
    }

    [Fact]
    public async Task A_run_with_nothing_found_announces_nothing()
    {
        var announced = 0;
        var recovery = new PendingRecovery(_game, _gate, () => [], _ => { });
        recovery.Reported += _ => announced++;

        await recovery.EnsureAsync(CancellationToken.None);

        Assert.Empty(recovery.LastNotes);
        Assert.Equal(0, announced);
    }

    [Fact]
    public async Task After_the_save_folder_changes_the_recovery_runs_again()
    {
        var runs = 0;
        var recovery = new PendingRecovery(_game, _gate, () =>
        {
            runs++;
            return [];
        }, _ => { });
        await recovery.EnsureAsync(CancellationToken.None);
        await recovery.EnsureAsync(CancellationToken.None);
        Assert.Equal(1, runs);

        recovery.Rearm();

        Assert.True(recovery.IsPending);
        await recovery.EnsureAsync(CancellationToken.None);
        Assert.Equal(2, runs);
    }

    // --- the game watcher never runs the recovery on the caller's thread -------------------------------------------

    [Fact]
    public async Task The_deferred_recovery_runs_off_the_thread_that_ticks_the_watcher()
    {
        var recoverThread = -1;
        var recovery = new PendingRecovery(_game, _gate, () =>
        {
            recoverThread = Environment.CurrentManagedThreadId;
            return [];
        }, _ => { });
        var session = new SettingsSession(new SettingsStore(_temp.Combine("settings.json")), new LauncherSettings());
        var cache = new SaveStatusCache(session, new SaveStatusReader(new SyncStateStore(_temp.Combine("state.json"))));
        var watcher = new GameWatcher(_game, _gate, cache, new FakeTimeProvider(), null, recovery);
        var tickThread = -1;
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            tickThread = Environment.CurrentManagedThreadId;
            try
            {
                watcher.TickAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.NotEqual(-1, recoverThread);
        Assert.NotEqual(tickThread, recoverThread);
        await Task.CompletedTask;
    }

    // --- a refresh caused by Settings waits for a running transfer ----------------------------------------------

    [Fact]
    public async Task A_settings_change_refreshes_the_status_only_after_the_transfer_ends()
    {
        var gameDir = _temp.Combine("game");
        SaveTreeBuilder.BuildGameDirWithSave(gameDir, "A");
        var session = new SettingsSession(new SettingsStore(_temp.Combine("settings.json")), new LauncherSettings());
        var cache = new SaveStatusCache(session, new SaveStatusReader(new SyncStateStore(_temp.Combine("state.json"))), _game, _gate);
        await cache.RefreshAsync();
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cache.Changed += () => refreshed.TrySetResult();

        var gateWaits = new Signal();
        _gate.WaitStarted += gateWaits.Raise;
        Assert.True(_gate.TryEnter(out var lease));
        Assert.Null(await session.SetGameDirAsync(gameDir));
        await gateWaits.WaitForAsync(1); /* the refresh queued behind the transfer instead of reading now */
        Assert.False(refreshed.Task.IsCompleted);
        lease.Dispose();

        await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.IsType<SaveStatus.Found>(cache.Current);
    }

    // --- PUT: "no save" is decided after the leftover recovery, under the gate ---------------------------------

    [Fact]
    public async Task A_save_folder_put_back_by_the_recovery_takes_the_put_instead_of_no_save()
    {
        using var rig = await ReceiverRig.CreateAsync(withSave: false);
        var recovery = new PendingRecovery(rig.Game, rig.Gate, () =>
        {
            ReceiverRig.SeedSave(rig.SaveDir); /* what the recovery of an interrupted swap does */
            return ["Restored the previous save from A.totksync-old."];
        }, _ => { });
        var receiver = new SaveReceiver(rig.Settings, rig.Game, rig.Gate, rig.Cache, rig.Backups, rig.Replacer, rig.SyncState, rig.Time, recovery);
        var zip = ZipBuilder.ContractZip("valid-save-tree.zip");

        var result = await receiver.ReceiveAsync(new PushRequest(zip.Length, _ => Task.FromResult(zip), IsForced: true), CancellationToken.None);

        Assert.IsType<ReceiveResult.Replaced>(result);
    }
}
