using TotkSync.Core.Replace;
using TotkSync.Core.Status;
using TotkSync.Core.Sync;

namespace TotkSync.Core.Game;

public sealed class GameWatcher(
    IGameProcess game,
    TransferGate gate,
    SaveStatusCache cache,
    TimeProvider time,
    Action<Exception>? onError = null,
    PendingRecovery? recovery = null) : IDisposable
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _tickLock = new(1, 1);
    private volatile bool _wasRunning;
    private string? _lastErrorMessage;

    public bool IsRunning => _wasRunning;

    public event Action<bool>? RunningChanged;

    public event Action? PcSaveHasNewProgress;

    /// <summary>Raised by the polling loop after every tick, errors included (tests wait for it instead of sleeping).</summary>
    internal event Action? TickFinished;

    /// <summary>Raised when a tick has to wait for the one still running (tests wait for it instead of sleeping).</summary>
    internal event Action? TickQueued;

    public Task Start() => Task.Run(() => RunAsync(_stop.Token));

    public void Dispose() => _stop.Cancel();

    public async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(PollInterval, time);
        try
        {
            await TickSurvivingErrorsAsync(ct);
            TickFinished?.Invoke();
            while (await timer.WaitForNextTickAsync(ct))
            {
                await TickSurvivingErrorsAsync(ct);
                TickFinished?.Invoke();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task TickSurvivingErrorsAsync(CancellationToken ct)
    {
        try
        {
            await TickAsync(ct);
            _lastErrorMessage = null;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            ReportOnce(error);
        }
    }

    private void ReportOnce(Exception error)
    {
        if (error.Message == _lastErrorMessage)
        {
            return;
        }
        _lastErrorMessage = error.Message;
        onError?.Invoke(error);
    }

    public async Task TickAsync(CancellationToken ct)
    {
        if (!_tickLock.Wait(0))
        {
            TickQueued?.Invoke();
            await _tickLock.WaitAsync(ct);
        }
        try
        {
            await ObserveAsync(ct);
        }
        finally
        {
            _tickLock.Release();
        }
    }

    private async Task ObserveAsync(CancellationToken ct)
    {
        var isRunning = game.IsRunning();
        var isTransition = isRunning != _wasRunning;
        _wasRunning = isRunning;
        if (isTransition)
        {
            RunningChanged?.Invoke(isRunning);
        }
        if (!isRunning && (isTransition || HasWorkDeferredByGame))
        {
            await ReportNewProgressAsync(ct);
        }
    }

    private bool HasWorkDeferredByGame => recovery?.IsPending == true || cache.Current is SaveStatus.GameRunning;

    private async Task ReportNewProgressAsync(CancellationToken ct)
    {
        using (await gate.EnterAsync(ct))
        {
            if (game.IsRunning())
            {
                return;
            }
            if (recovery is not null)
            {
                await Task.Run(recovery.RunHoldingGate, CancellationToken.None);
            }
            await cache.RefreshAsync();
        }
        if (cache.Current is SaveStatus.Found { Sync: SyncStatus.PcHasNewProgress })
        {
            PcSaveHasNewProgress?.Invoke();
        }
    }
}
