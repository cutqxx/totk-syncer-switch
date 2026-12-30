using System.ComponentModel;
using TotkSync.Core.LauncherUpdate;
using TotkSync.Core.Recomp;
using TotkSync.Tests.Support;

namespace TotkSync.Tests.Core.LauncherUpdate;

/// <summary>Real files, fake processes: what is on disk and what was started after each way an update can go.</summary>
public sealed class LauncherSwapTests : IDisposable
{
    private static readonly RecompVersion Version = new(1, 0, 6);
    private readonly TempDir _temp = new();
    private readonly LauncherUpdateStore _store;
    private readonly FakeProcesses _processes = new();
    private readonly string _target;
    private readonly string _newExe;
    private TimeSpan _slept;

    public LauncherSwapTests()
    {
        _store = new LauncherUpdateStore(_temp.Combine("updates"));
        _target = Path.Combine(Directory.CreateDirectory(_temp.Combine("app")).FullName, "TotkSync.exe");
        _newExe = _store.ExeOf(Version);
        Directory.CreateDirectory(Path.GetDirectoryName(_newExe)!);
        File.WriteAllText(_target, "old");
        File.WriteAllText(_newExe, "new");
        _processes.OnStart = OpenIfUpdated;
    }

    public void Dispose() => _temp.Dispose();

    private void OpenIfUpdated(IReadOnlyList<string> arguments)
    {
        if (LauncherArguments.IsFirstStartAfterUpdate(arguments))
        {
            File.WriteAllText(_store.StartedMarker, "");
        }
    }

    private SwapOutcome Run(Action<TimeSpan>? sleep = null) =>
        new LauncherSwap(_processes, _store, pause =>
        {
            _slept += pause;
            sleep?.Invoke(pause);
        }).Run(new SwapRequest(42, _target, _newExe, Version));

    private void AssertOldLauncherIsBack()
    {
        Assert.Equal("old", File.ReadAllText(_target));
        Assert.Equal([_target], Directory.GetFiles(Path.GetDirectoryName(_target)!));
        Assert.Equal(_target, _processes.Started[^1]);
    }

    [Fact]
    public void The_new_launcher_takes_the_place_of_the_old_one_and_is_started()
    {
        Assert.Equal(SwapOutcome.Updated, Run());

        Assert.Equal("new", File.ReadAllText(_target));
        Assert.Equal([_target], Directory.GetFiles(Path.GetDirectoryName(_target)!));
        Assert.Equal(_target, _processes.Started.Single());
        Assert.Equal("", _store.TakeNotice());
        Assert.Null(_store.SkippedVersion);
        Assert.False(File.Exists(_store.StartedMarker));
    }

    [Fact]
    public void A_launcher_that_opens_slowly_is_waited_for()
    {
        _processes.OnStart = _ => { };

        var outcome = Run(_ =>
        {
            if (_slept >= TimeSpan.FromSeconds(50))
            {
                File.WriteAllText(_store.StartedMarker, "");
            }
        });

        Assert.Equal(SwapOutcome.Updated, outcome);
    }

    [Fact]
    public void A_launcher_that_never_opens_is_stopped_and_rolled_back()
    {
        _processes.OnStart = _ => { };

        Assert.Equal(SwapOutcome.RolledBack, Run());

        Assert.Equal(1, _processes.Killed);
        Assert.Equal(LauncherSwap.OpenTimeout, _slept);
        AssertOldLauncherIsBack();
        Assert.Equal(Version, _store.SkippedVersion);
        Assert.StartsWith("Version 1.0.6 didn't open", _store.TakeNotice());
    }

    [Fact]
    public void A_launcher_that_crashes_at_start_is_rolled_back_at_once()
    {
        _processes.OnStart = _ => { };
        _processes.ExitsAtOnce = true;

        Assert.Equal(SwapOutcome.RolledBack, Run());

        Assert.Equal((0, TimeSpan.Zero), (_processes.Killed, _slept));
        AssertOldLauncherIsBack();
        Assert.Equal(Version, _store.SkippedVersion);
    }

    [Fact]
    public void A_file_windows_refuses_to_start_is_rolled_back()
    {
        _processes.FailFirstStart = true;

        Assert.Equal(SwapOutcome.RolledBack, Run());

        AssertOldLauncherIsBack();
    }

    [Fact]
    public void A_marker_left_by_an_earlier_update_does_not_count()
    {
        File.WriteAllText(_store.StartedMarker, "");
        _processes.OnStart = _ => { };

        Assert.Equal(SwapOutcome.RolledBack, Run());
    }

    [Fact]
    public void An_old_launcher_that_does_not_close_is_left_alone()
    {
        _processes.OldExits = false;

        Assert.Equal(SwapOutcome.OldLauncherStillRuns, Run());

        Assert.Equal("old", File.ReadAllText(_target));
        Assert.Empty(_processes.Started);
        Assert.Contains("did not close in time", _store.TakeNotice());
    }

    [Fact]
    public void A_locked_launcher_file_keeps_the_old_version_and_the_update_can_be_tried_again()
    {
        using (new FileStream(_target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(SwapOutcome.NotReplaced, Run());
        }

        AssertOldLauncherIsBack();
        Assert.Null(_store.SkippedVersion);
        Assert.StartsWith("Couldn't install the update to 1.0.6", _store.TakeNotice());
    }

    [Fact]
    public void A_launcher_file_locked_for_a_moment_is_still_replaced()
    {
        var antivirus = new FileStream(_target, FileMode.Open, FileAccess.Read, FileShare.Read);

        Assert.Equal(SwapOutcome.Updated, Run(_ => antivirus.Dispose()));
        Assert.Equal("new", File.ReadAllText(_target));
    }

    [Fact]
    public void A_missing_download_never_brings_back_a_stale_spare_copy()
    {
        File.WriteAllText(_target + ".old", "stale");
        File.Delete(_newExe);

        Assert.Equal(SwapOutcome.NotReplaced, Run());

        AssertOldLauncherIsBack();
    }

    [Fact]
    public void The_handover_leaves_a_running_helper_to_its_work()
    {
        Handover();

        Assert.Equal([_newExe], _processes.Started);
        Assert.Equal("", _store.TakeNotice());
        var request = LauncherArguments.ParseSwap(_processes.LastArguments, _newExe);
        Assert.Equal(new SwapRequest(42, _target, _newExe, Version), request);
    }

    [Fact]
    public void A_download_that_dies_as_helper_is_skipped_and_the_old_launcher_reopens()
    {
        _processes.ExitsAtOnce = true;

        Handover();

        Assert.Equal([_newExe, _target], _processes.Started);
        Assert.Equal(Version, _store.SkippedVersion);
        Assert.StartsWith("Version 1.0.6 doesn't run", _store.TakeNotice());
    }

    [Fact]
    public void A_helper_windows_refuses_to_start_reopens_the_old_launcher()
    {
        _processes.FailFirstStart = true;

        Handover();

        Assert.Equal(_target, _processes.Started[^1]);
        Assert.StartsWith("Couldn't start the update to 1.0.6", _store.TakeNotice());
    }

    [Fact]
    public void Other_command_lines_are_not_an_update()
    {
        Assert.Null(LauncherArguments.ParseSwap([], _newExe));
        Assert.Null(LauncherArguments.ParseSwap(["--finish-update", "x", _target, "1.0.6"], _newExe));
        Assert.Null(LauncherArguments.ParseSwap(["--finish-update", "42", "TotkSync.exe", "1.0.6"], _newExe));
        Assert.Null(LauncherArguments.ParseSwap(["--finish-update", "42", _target, "newest"], _newExe));
        Assert.False(LauncherArguments.IsFirstStartAfterUpdate([]));
    }

    [Fact]
    public void Real_processes_are_waited_for_and_stopped()
    {
        var processes = new LauncherProcesses();
        var shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        Assert.True(processes.Start(shell, "/c", "exit").WaitForExit(TimeSpan.FromSeconds(20)));
        var waiting = processes.Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n", "60", "127.0.0.1");
        Assert.False(waiting.WaitForExit(TimeSpan.Zero));

        waiting.Kill();

        Assert.True(waiting.WaitForExit(TimeSpan.Zero));
        Assert.True(processes.WaitForExit(int.MaxValue, TimeSpan.Zero)); /* no such process */
        Assert.False(processes.WaitForExit(Environment.ProcessId, TimeSpan.Zero));
    }

    private void Handover() => new LauncherHandover(_processes, _store).Start(
        new LauncherUpdateStatus.ReadyToRestart(new LauncherRelease(Version, 3, ""), _newExe), _target, 42);

    private sealed class FakeProcesses : ILauncherProcesses, ILauncherChild
    {
        public List<string> Started { get; } = [];

        public IReadOnlyList<string> LastArguments { get; private set; } = [];

        public Action<IReadOnlyList<string>> OnStart { get; set; } = _ => { };

        public bool OldExits { get; set; } = true;

        public bool ExitsAtOnce { get; set; }

        public bool FailFirstStart { get; set; }

        public int Killed { get; private set; }

        public bool WaitForExit(int processId, TimeSpan timeout) => OldExits;

        public ILauncherChild Start(string exe, params IReadOnlyList<string> arguments)
        {
            Started.Add(exe);
            LastArguments = arguments;
            if (FailFirstStart && Started.Count == 1)
            {
                throw new Win32Exception("not a valid application");
            }
            OnStart(arguments);
            return this;
        }

        public bool WaitForExit(TimeSpan timeout) => ExitsAtOnce;

        public void Kill() => Killed++;
    }
}
