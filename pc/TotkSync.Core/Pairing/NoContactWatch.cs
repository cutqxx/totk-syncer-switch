namespace TotkSync.Core.Pairing;

/// <summary>
/// Notices when the server has been running for <see cref="QuietPeriod"/> without a single request: the Switch most
/// likely can't reach the PC (Windows Firewall, wrong address or port). Every new start of the server arms it again;
/// any request disarms it and hides the hint.
/// </summary>
public sealed class NoContactWatch(TimeProvider time) : IDisposable
{
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMinutes(2);

    private readonly Lock _lock = new();
    private ITimer? _timer;
    private bool _isRunning;
    private bool _hasContact;
    private bool _isQuietTooLong;

    /// <summary>Raised when <see cref="IsQuietTooLong"/> changes; may come from a timer thread.</summary>
    public event Action? Changed;

    public bool IsQuietTooLong
    {
        get
        {
            lock (_lock)
            {
                return _isQuietTooLong;
            }
        }
    }

    public void ServerRunning(bool isRunning)
    {
        bool changed;
        lock (_lock)
        {
            if (isRunning == _isRunning)
            {
                return;
            }
            _isRunning = isRunning;
            _hasContact = false;
            StopTimer();
            if (isRunning)
            {
                _timer = time.CreateTimer(_ => Elapse(), null, QuietPeriod, Timeout.InfiniteTimeSpan);
            }
            changed = SetQuiet(false);
        }
        Notify(changed);
    }

    public void RequestSeen()
    {
        bool changed;
        lock (_lock)
        {
            _hasContact = true;
            StopTimer();
            changed = SetQuiet(false);
        }
        Notify(changed);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            StopTimer();
        }
    }

    private void Elapse()
    {
        bool changed;
        lock (_lock)
        {
            changed = _isRunning && !_hasContact && SetQuiet(true);
        }
        Notify(changed);
    }

    private bool SetQuiet(bool value)
    {
        var changed = _isQuietTooLong != value;
        _isQuietTooLong = value;
        return changed;
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void Notify(bool changed)
    {
        if (changed)
        {
            Changed?.Invoke();
        }
    }
}
