using TotkSync.Core.Game;
using TotkSync.Core.Sync;

namespace TotkSync.Core.Replace;

public sealed class PendingRecovery(
    IGameProcess game,
    TransferGate gate,
    Func<IReadOnlyList<string>> recover,
    Action<IReadOnlyList<string>> report)
{
    private volatile bool _isDone;
    private volatile IReadOnlyList<string> _lastNotes = [];

    public bool IsPending => !_isDone;

    /// <summary>What the last run reported (empty when it found nothing to do).</summary>
    public IReadOnlyList<string> LastNotes => _lastNotes;

    /// <summary>Raised after a run that had something to report; may come from any thread.</summary>
    public event Action<IReadOnlyList<string>>? Reported;

    /// <summary>The game or save folder changed: look for leftovers again next time someone holds the gate.</summary>
    public void Rearm() => _isDone = false;

    public async Task EnsureAsync(CancellationToken ct)
    {
        if (_isDone)
        {
            return;
        }
        using (await gate.EnterAsync(ct))
        {
            await Task.Run(RunHoldingGate, CancellationToken.None);
        }
    }

    public void RunHoldingGate()
    {
        if (_isDone || game.IsRunning())
        {
            return;
        }
        _isDone = true;
        var notes = recover();
        report(notes);
        if (notes.Count > 0)
        {
            _lastNotes = notes;
            Reported?.Invoke(notes);
        }
    }
}
