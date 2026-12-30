using Microsoft.Extensions.Time.Testing;
using TotkSync.Core.Pairing;

namespace TotkSync.Tests.Core;

public sealed class NoContactWatchTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly NoContactWatch _watch;
    private int _changes;

    public NoContactWatchTests()
    {
        _watch = new NoContactWatch(_time);
        _watch.Changed += () => _changes++;
    }

    public void Dispose() => _watch.Dispose();

    [Fact]
    public void Two_minutes_of_a_running_server_without_a_request_raise_the_hint()
    {
        _watch.ServerRunning(true);

        _time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
        Assert.False(_watch.IsQuietTooLong);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(_watch.IsQuietTooLong);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void A_request_within_two_minutes_means_the_hint_never_shows()
    {
        _watch.ServerRunning(true);
        _time.Advance(TimeSpan.FromSeconds(30));

        _watch.RequestSeen();
        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.False(_watch.IsQuietTooLong);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void The_first_request_after_the_hint_hides_it()
    {
        _watch.ServerRunning(true);
        _time.Advance(NoContactWatch.QuietPeriod);

        _watch.RequestSeen();

        Assert.False(_watch.IsQuietTooLong);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void A_server_that_is_not_running_gives_no_hint_and_stopping_hides_it()
    {
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.False(_watch.IsQuietTooLong);

        _watch.ServerRunning(true);
        _time.Advance(NoContactWatch.QuietPeriod);
        _watch.ServerRunning(false);
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.False(_watch.IsQuietTooLong);
    }

    [Fact]
    public void A_restart_on_another_port_arms_the_watch_again_even_after_contact()
    {
        _watch.ServerRunning(true);
        _watch.RequestSeen();
        _watch.ServerRunning(false);

        _watch.ServerRunning(true);
        _time.Advance(NoContactWatch.QuietPeriod);

        Assert.True(_watch.IsQuietTooLong);
    }

    [Fact]
    public void Repeating_the_same_server_state_does_not_restart_the_two_minutes()
    {
        _watch.ServerRunning(true);
        _time.Advance(TimeSpan.FromMinutes(1));
        _watch.ServerRunning(true);
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.True(_watch.IsQuietTooLong);
    }
}
