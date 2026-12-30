using System.Security.Cryptography;
using Microsoft.Extensions.Time.Testing;
using TotkSync.Core.LauncherUpdate;
using TotkSync.Core.Recomp;
using TotkSync.Tests.Support;

namespace TotkSync.Tests.Core.LauncherUpdate;

public sealed class LauncherUpdaterTests : IDisposable
{
    private static readonly RecompVersion Installed = new(1, 0, 5);
    private readonly TempDir _temp = new();
    private readonly FakeGameProcess _game = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeReleases _releases = new();
    private readonly FakeDownloader _downloader = new();
    private readonly LauncherUpdateStore _store;
    private readonly LauncherUpdater _updater;
    private readonly string _appDir;
    private long _freeBytes = 1L << 40;

    public LauncherUpdaterTests()
    {
        _appDir = Directory.CreateDirectory(_temp.Combine("app")).FullName;
        _store = new LauncherUpdateStore(_temp.Combine("updates"));
        _updater = new LauncherUpdater(
            Installed, Path.Combine(_appDir, "TotkSync.exe"), _game, _releases, _downloader, _store, _time, _ => _freeBytes);
        Offer("1.0.6");
    }

    public void Dispose()
    {
        _updater.Dispose();
        _temp.Dispose();
    }

    private void Offer(string version) => _releases.Answer = new LauncherReleaseLookup.Found(new LauncherRelease(
        RecompVersion.TryParse(version)!.Value, _downloader.Content.Length, Convert.ToHexStringLower(SHA256.HashData(_downloader.Content))));

    [Fact]
    public async Task A_newer_release_is_offered()
    {
        await _updater.CheckAsync();

        Assert.Equal(new RecompVersion(1, 0, 6), Assert.IsType<LauncherUpdateStatus.Available>(_updater.Status).Release.Version);
    }

    [Theory]
    [InlineData("1.0.5")]
    [InlineData("1.0.4")]
    public async Task The_same_or_an_older_release_is_not_offered(string version)
    {
        Offer(version);

        await _updater.CheckAsync();

        Assert.IsType<LauncherUpdateStatus.UpToDate>(_updater.Status);
    }

    [Fact]
    public async Task A_rolled_back_version_is_not_offered_again_but_the_next_one_is()
    {
        _store.Skip(new RecompVersion(1, 0, 6));
        await _updater.CheckAsync();
        Assert.IsType<LauncherUpdateStatus.Skipped>(_updater.Status);

        Offer("1.0.7");
        await _updater.CheckAsync();

        Assert.IsType<LauncherUpdateStatus.Available>(_updater.Status);
    }

    [Fact]
    public async Task A_failed_check_shows_its_reason_but_keeps_an_update_already_offered()
    {
        var offer = _releases.Answer;
        _releases.Answer = new LauncherReleaseLookup.Failed("no network");
        await _updater.CheckAsync();
        Assert.Equal("no network", Assert.IsType<LauncherUpdateStatus.CheckFailed>(_updater.Status).Reason);

        _releases.Answer = offer;
        await _updater.CheckAsync();
        _releases.Answer = new LauncherReleaseLookup.Failed("no network");
        await _updater.CheckAsync();

        Assert.IsType<LauncherUpdateStatus.Available>(_updater.Status);
    }

    [Fact]
    public async Task Checks_run_at_start_and_every_hour()
    {
        var checks = new Signal();
        _releases.Asked += checks.Raise;
        _updater.Start();
        await checks.WaitForAsync(1);

        _time.Advance(TimeSpan.FromMinutes(59));
        Assert.Equal(1, _releases.Calls);
        _time.Advance(TimeSpan.FromMinutes(1));

        await checks.WaitForAsync(2);
    }

    [Fact]
    public async Task Update_downloads_the_checked_exe_and_leaves_the_launcher_folder_alone()
    {
        await _updater.CheckAsync();

        await _updater.UpdateAsync();

        var ready = Assert.IsType<LauncherUpdateStatus.ReadyToRestart>(_updater.Status);
        Assert.Equal(_store.ExeOf(new RecompVersion(1, 0, 6)), ready.NewExe);
        Assert.Equal(_downloader.Content, File.ReadAllBytes(ready.NewExe));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(ready.NewExe)!));
        Assert.Empty(Directory.GetFileSystemEntries(_appDir));
    }

    [Fact]
    public async Task A_check_does_not_disturb_an_update_that_is_ready()
    {
        await _updater.CheckAsync();
        await _updater.UpdateAsync();

        await _updater.CheckAsync();

        Assert.IsType<LauncherUpdateStatus.ReadyToRestart>(_updater.Status);
        Assert.Equal(1, _releases.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_damaged_download_is_deleted_and_offered_again(bool sameLength)
    {
        await _updater.CheckAsync();
        _downloader.Content = sameLength ? [9, 9, 9, 9] : [1, 2];

        await _updater.UpdateAsync();

        await AssertRefusedAsync("The download is damaged, try again.");
    }

    [Fact]
    public async Task A_broken_connection_is_reported_and_the_update_offered_again()
    {
        await _updater.CheckAsync();
        _downloader.Failure = new HttpRequestException("connection lost");

        await _updater.UpdateAsync();

        await AssertRefusedAsync("connection lost");
    }

    [Fact]
    public async Task A_running_game_stops_the_update_before_the_download()
    {
        await _updater.CheckAsync();
        _game.Running = true;

        await _updater.UpdateAsync();

        await AssertRefusedAsync("Close TotK first, then update.");
        Assert.Equal(0, _downloader.Calls);
    }

    [Fact]
    public async Task Too_little_disk_space_stops_the_update_before_the_download()
    {
        await _updater.CheckAsync();
        _freeBytes = 1;

        await _updater.UpdateAsync();

        Assert.StartsWith("Not enough disk space", _updater.LastError);
        Assert.Equal(0, _downloader.Calls);
    }

    [Fact]
    public async Task A_launcher_folder_that_cannot_be_written_stops_the_update_before_the_download()
    {
        await _updater.CheckAsync();
        Directory.Delete(_appDir);

        await _updater.UpdateAsync();

        Assert.StartsWith("The launcher can't write to its own folder", _updater.LastError);
        Assert.Equal(0, _downloader.Calls);
    }

    [Fact]
    public async Task Cancel_stops_the_download_without_an_error()
    {
        await _updater.CheckAsync();
        _downloader.Block = true;
        var update = _updater.UpdateAsync();
        await _downloader.Blocked.Task;

        _updater.Cancel();
        await update;

        await AssertRefusedAsync("");
    }

    [Fact]
    public void Start_deletes_old_downloads_but_not_the_notes()
    {
        Directory.CreateDirectory(Path.Combine(_store.Dir, "1.0.4"));
        File.WriteAllText(Path.Combine(_store.Dir, "1.0.4", "TotkSync.exe"), "old");
        _store.Skip(new RecompVersion(1, 0, 4));

        _updater.Start();

        Assert.Empty(Directory.GetDirectories(_store.Dir));
        Assert.Equal(new RecompVersion(1, 0, 4), _store.SkippedVersion);
    }

    private Task AssertRefusedAsync(string error)
    {
        Assert.IsType<LauncherUpdateStatus.Available>(_updater.Status);
        Assert.Equal(error, _updater.LastError);
        Assert.False(Directory.Exists(Path.Combine(_store.Dir, "1.0.6")));
        return Task.CompletedTask;
    }

    private sealed class FakeReleases : ILauncherReleaseSource
    {
        public LauncherReleaseLookup Answer { get; set; } = new LauncherReleaseLookup.Failed("not set");

        public int Calls { get; private set; }

        public event Action? Asked;

        public Task<LauncherReleaseLookup> GetLatestAsync(CancellationToken ct)
        {
            Calls++;
            Asked?.Invoke();
            return Task.FromResult(Answer);
        }
    }

    private sealed class FakeDownloader : IFileDownloader
    {
        public byte[] Content { get; set; } = [1, 2, 3, 4];

        public int Calls { get; private set; }

        public Exception? Failure { get; set; }

        public bool Block { get; set; }

        public TaskCompletionSource Blocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task DownloadAsync(Uri url, string destination, Action<long, long?> progress, CancellationToken ct)
        {
            Calls++;
            await File.WriteAllBytesAsync(destination, Content, ct);
            progress(Content.Length, Content.Length);
            if (Failure is not null)
            {
                throw Failure;
            }
            if (Block)
            {
                Blocked.TrySetResult();
                await Task.Delay(Timeout.Infinite, ct);
            }
        }
    }
}
