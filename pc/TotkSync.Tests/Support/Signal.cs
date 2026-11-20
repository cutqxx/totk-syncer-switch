namespace TotkSync.Tests.Support;

/// <summary>Counts how often an event fired and lets a test await a count, instead of sleeping and hoping.</summary>
public sealed class Signal
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly List<(int Count, TaskCompletionSource Done)> _waiters = [];
    private int _count;

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _count;
            }
        }
    }

    public void Raise()
    {
        List<TaskCompletionSource> reached;
        lock (_lock)
        {
            _count++;
            reached = _waiters.Where(waiter => waiter.Count <= _count).Select(waiter => waiter.Done).ToList();
            _waiters.RemoveAll(waiter => waiter.Count <= _count);
        }
        reached.ForEach(done => done.TrySetResult());
    }

    public Task WaitForAsync(int count = 1)
    {
        lock (_lock)
        {
            if (_count >= count)
            {
                return Task.CompletedTask;
            }
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((count, done));
            return done.Task.WaitAsync(Timeout);
        }
    }
}
