using TotkSync.Core.Game;
using TotkSync.Core.Settings;
using TotkSync.Core.Sync;

namespace TotkSync.Core.Status;

public sealed class SaveStatusCache
{
    private readonly SettingsSession _settings;
    private readonly SaveStatusReader _reader;
    private readonly IGameProcess? _game;
    private readonly TransferGate? _gate;
    private int _latestRequest;
    private SaveStatus? _current;

    public SaveStatusCache(SettingsSession settings, SaveStatusReader reader, IGameProcess? game = null, TransferGate? gate = null)
    {
        _game = game;
        _gate = gate;
        _settings = settings;
        _reader = reader;
        _settings.Changed += () => _ = RefreshAfterSettingsChangeAsync();
    }

    public SaveStatus? Current => Volatile.Read(ref _current);

    public event Action? Changed;

    public async Task RefreshAsync()
    {
        var request = Interlocked.Increment(ref _latestRequest);
        var snapshot = _settings.Current;
        var status = await Task.Run(() => ReadUnlessGameRunning(snapshot));
        if (status is null)
        {
            return;
        }
        if (request != Volatile.Read(ref _latestRequest))
        {
            return;
        }
        Volatile.Write(ref _current, status);
        Changed?.Invoke();
    }

    /// <summary>Not while a save is being replaced: the folder may be half swapped. Callers that hold the gate use RefreshAsync.</summary>
    private async Task RefreshAfterSettingsChangeAsync()
    {
        if (_gate is null)
        {
            await RefreshAsync();
            return;
        }
        using (await _gate.EnterAsync(CancellationToken.None))
        {
            await RefreshAsync();
        }
    }

    private SaveStatus? ReadUnlessGameRunning(LauncherSettings settings)
    {
        if (_game?.IsRunning() != true || string.IsNullOrWhiteSpace(settings.GameDir))
        {
            return _reader.Read(settings);
        }
        return Current is null ? new SaveStatus.GameRunning() : null;
    }
}
