using Microsoft.Extensions.Time.Testing;
using TotkSync.Core.Recomp;
using TotkSync.Core.Settings;
using TotkSync.Tests.Support;

namespace TotkSync.Tests.Core.Recomp;

public sealed class RecompUpdaterTests : IDisposable
{
    private readonly TempDir _temp = new();
    private readonly FakeGameProcess _game = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeReleases _releases = new();
    private readonly FakeDownloader _downloader = new();
    private readonly FakeInstaller _installer = new();
    private readonly string _gameDir;
    private readonly string _recompDir;
    private readonly SettingsSession _settings;
    private long _freeBytes = 50L << 30;
    private RecompUpdater? _updater;

    public RecompUpdaterTests()
    {
        _gameDir = Directory.CreateDirectory(_temp.Combine("game")).FullName;
        _recompDir = _temp.Combine("appdata", "recomp");
        _settings = new SettingsSession(new SettingsStore(_temp.Combine("settings.json")), new LauncherSettings(GameDir: _gameDir));
        Installed("0.4.1+6151ac4f");
        _downloader.Zip = RecompSetupFilesTests.MakeSetupZip(_temp.Combine("served.zip"));
        _releases.Answer = Found("0.4.2", RecompSetupFiles.Sha256OfFile(_downloader.Zip));
    }

    public void Dispose()
    {
        _updater?.Dispose();
        _temp.Dispose();
    }

    private RecompUpdater Updater => _updater ??= new RecompUpdater(
        _settings, _game, _releases, _downloader, _installer, _recompDir, _time, _ => _freeBytes);

    private void Installed(string release) =>
        File.WriteAllText(Path.Combine(_gameDir, "totk-install.json"), $$"""{ "release": "{{release}}" }""");

    private static ReleaseLookup Found(string version, string? sha256, long size = 1000) => new ReleaseLookup.Found(new RecompRelease(
        RecompVersion.TryParse(version)!.Value, $"TotK-Setup-{version}-windows.zip",
        new Uri($"https://example.test/TotK-Setup-{version}-windows.zip"), size, sha256, null));

    private string SetupFolder => Path.Combine(_recompDir, "TotK-Setup-0.4.2-windows");

    // --- U1: check --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_newer_release_makes_the_update_available()
    {
        await Updater.CheckAsync();

        var available = Assert.IsType<UpdateStatus.Available>(Updater.Status);
        Assert.Equal((new RecompVersion(0, 4, 1), new RecompVersion(0, 4, 2)), (available.Installed, available.Release.Version));
    }

    [Theory]
    [InlineData("0.4.2+aaa")]
    [InlineData("0.5.0+bbb")]
    public async Task The_same_or_a_newer_install_is_up_to_date(string installed)
    {
        Installed(installed);

        await Updater.CheckAsync();

        Assert.IsType<UpdateStatus.UpToDate>(Updater.Status);
    }

    [Fact]
    public async Task Without_totk_install_json_the_version_is_unknown_and_github_is_not_asked()
    {
        File.Delete(Path.Combine(_gameDir, "totk-install.json"));

        await Updater.CheckAsync();

        Assert.IsType<UpdateStatus.InstalledUnknown>(Updater.Status);
        Assert.Equal(0, _releases.Calls);
    }

    [Fact]
    public async Task A_failed_lookup_is_shown_with_its_reason()
    {
        _releases.Answer = new ReleaseLookup.Failed("GitHub is not reachable: no network");

        await Updater.CheckAsync();

        Assert.Equal("GitHub is not reachable: no network", Assert.IsType<UpdateStatus.CheckFailed>(Updater.Status).Reason);
    }

    [Fact]
    public async Task Checks_run_at_start_and_every_six_hours_but_not_in_between()
    {
        var checks = new Signal();
        _releases.Asked += checks.Raise;
        Updater.Start();
        await checks.WaitForAsync(1);

        _time.Advance(RecompUpdater.CheckInterval - TimeSpan.FromMinutes(1));
        Assert.Equal(1, _releases.Calls);
        _time.Advance(TimeSpan.FromMinutes(1));
        await checks.WaitForAsync(2);
    }

    // --- U2 / U3: the update ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Update_downloads_checks_unpacks_and_starts_the_installer()
    {
        await Updater.CheckAsync();

        await Updater.UpdateAsync();

        Assert.IsType<UpdateStatus.InstallerRunning>(Updater.Status);
        Assert.Equal(Path.Combine(SetupFolder, "TotK-Setup.exe"), _installer.Started);
        Assert.True(File.Exists(Path.Combine(SetupFolder, "VERSION")));
        Assert.Empty(Directory.GetFiles(_recompDir)); /* neither the .part nor the .zip stays */
        Assert.Equal("", Updater.LastError);
    }

    [Fact]
    public async Task Progress_is_reported_once_per_percent()
    {
        await Updater.CheckAsync();
        var downloading = new List<UpdateStatus.Downloading>();
        Updater.Changed += () =>
        {
            if (Updater.Status is UpdateStatus.Downloading status)
            {
                downloading.Add(status);
            }
        };

        await Updater.UpdateAsync();

        var percents = downloading.Select(status => (int)(status.Received * 100 / status.Total)).ToList();
        Assert.Equal(3, percents.Count); /* the repeated half-way report is not shown twice */
        Assert.Equal((0, 100), (percents[0], percents[^1]));
        Assert.InRange(percents[1], 49, 50);
    }

    [Fact]
    public async Task When_the_installer_closes_the_installed_version_is_checked_again()
    {
        await Updater.CheckAsync();
        await Updater.UpdateAsync();
        var settled = new Signal();
        Updater.Changed += () =>
        {
            if (Updater.Status is UpdateStatus.UpToDate)
            {
                settled.Raise();
            }
        };

        Installed("0.4.2+newbuild");
        _installer.Exit();

        await settled.WaitForAsync(1);
        Assert.Equal(new RecompVersion(0, 4, 2), Assert.IsType<UpdateStatus.UpToDate>(Updater.Status).Installed);
    }

    [Fact]
    public async Task A_running_game_stops_the_update_before_anything_is_downloaded()
    {
        await Updater.CheckAsync();
        _game.Running = true;

        await Updater.UpdateAsync();

        Assert.IsType<UpdateStatus.Available>(Updater.Status);
        Assert.Equal("Close TotK first, then update.", Updater.LastError);
        Assert.Equal(0, _downloader.Calls);
    }

    [Fact]
    public async Task A_build_without_a_checksum_is_not_downloaded()
    {
        _releases.Answer = Found("0.4.2", sha256: null);
        await Updater.CheckAsync();

        await Updater.UpdateAsync();

        Assert.Equal("GitHub gave no checksum for this build, so it is not downloaded.", Updater.LastError);
        Assert.Equal(0, _downloader.Calls);
    }

    [Fact]
    public async Task Too_little_disk_space_is_said_before_downloading()
    {
        _releases.Answer = Found("0.4.2", "00", size: 160L << 20);
        _freeBytes = 300L << 20;
        await Updater.CheckAsync();

        await Updater.UpdateAsync();

        Assert.Equal("Not enough disk space: 1024 MB needed, 300 MB free.", Updater.LastError);
        Assert.Equal(0, _downloader.Calls);
    }

    [Fact]
    public async Task A_damaged_download_is_deleted_and_nothing_is_started()
    {
        _releases.Answer = Found("0.4.2", new string('0', 64));
        await Updater.CheckAsync();

        await Updater.UpdateAsync();

        Assert.IsType<UpdateStatus.Available>(Updater.Status);
        Assert.Equal("Download is damaged, try again.", Updater.LastError);
        Assert.Null(_installer.Started);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_recompDir));
    }

    [Fact]
    public async Task Cancel_stops_the_download_deletes_the_part_and_offers_the_update_again()
    {
        await Updater.CheckAsync();
        _downloader.BlockAfterFirstChunk = true;
        var update = Updater.UpdateAsync();
        await _downloader.Blocked.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Updater.Cancel();
        await update;

        Assert.IsType<UpdateStatus.Available>(Updater.Status);
        Assert.Equal("", Updater.LastError);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_recompDir));
    }

    [Fact]
    public async Task A_dropped_connection_is_reported_and_leaves_no_partial_file()
    {
        await Updater.CheckAsync();
        _downloader.Failure = new HttpRequestException("The response ended prematurely.");

        await Updater.UpdateAsync();

        Assert.IsType<UpdateStatus.Available>(Updater.Status);
        Assert.Equal("The response ended prematurely.", Updater.LastError);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_recompDir));
    }

    [Fact]
    public async Task An_installer_windows_refuses_to_start_is_reported()
    {
        await Updater.CheckAsync();
        _installer.Failure = new System.ComponentModel.Win32Exception("The operation was canceled by the user.");

        await Updater.UpdateAsync();

        Assert.IsType<UpdateStatus.Available>(Updater.Status);
        Assert.Equal("The operation was canceled by the user.", Updater.LastError);
    }

    [Fact]
    public async Task Checks_wait_while_the_installer_runs()
    {
        await Updater.CheckAsync();
        await Updater.UpdateAsync();
        var calls = _releases.Calls;

        await Updater.CheckAsync();

        Assert.IsType<UpdateStatus.InstallerRunning>(Updater.Status);
        Assert.Equal(calls, _releases.Calls);
    }

    [Fact]
    public async Task The_installer_folder_the_game_uses_survives_and_old_installers_go()
    {
        var used = Directory.CreateDirectory(Path.Combine(_recompDir, "TotK-Setup-0.3.12-windows")).FullName;
        Directory.CreateDirectory(Path.Combine(_recompDir, "TotK-Setup-0.4.0-windows"));
        Directory.CreateDirectory(Path.Combine(_recompDir, "TotK-Setup-0.4.1-windows"));
        Directory.CreateDirectory(Path.Combine(_gameDir, "build-cache"));
        File.WriteAllLines(Path.Combine(_gameDir, "build-cache", "rebuild.txt"), ["--root", used]);
        await Updater.CheckAsync();

        await Updater.UpdateAsync();

        Assert.Equal(
            ["TotK-Setup-0.3.12-windows", "TotK-Setup-0.4.1-windows", "TotK-Setup-0.4.2-windows"],
            Directory.GetDirectories(_recompDir).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    private sealed class FakeReleases : IRecompReleaseSource
    {
        public ReleaseLookup Answer { get; set; } = new ReleaseLookup.Failed("not set");

        public int Calls { get; private set; }

        public event Action? Asked;

        public Task<ReleaseLookup> GetLatestAsync(CancellationToken ct)
        {
            Calls++;
            Asked?.Invoke();
            return Task.FromResult(Answer);
        }
    }

    private sealed class FakeDownloader : IFileDownloader
    {
        public string Zip { get; set; } = "";

        public int Calls { get; private set; }

        public Exception? Failure { get; set; }

        public bool BlockAfterFirstChunk { get; set; }

        public TaskCompletionSource Blocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task DownloadAsync(Uri url, string destination, Action<long, long?> progress, CancellationToken ct)
        {
            Calls++;
            var bytes = File.ReadAllBytes(Zip);
            await using var target = new FileStream(destination, FileMode.CreateNew);
            var half = bytes.Length / 2;
            await target.WriteAsync(bytes.AsMemory(0, half), ct);
            progress(half, bytes.Length);
            progress(half, bytes.Length);
            if (Failure is not null)
            {
                throw Failure;
            }
            if (BlockAfterFirstChunk)
            {
                Blocked.TrySetResult();
                await Task.Delay(Timeout.Infinite, ct);
            }
            await target.WriteAsync(bytes.AsMemory(half), ct);
            progress(bytes.Length, bytes.Length);
        }
    }

    private sealed class FakeInstaller : IInstallerRunner
    {
        private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string? Started { get; private set; }

        public Exception? Failure { get; set; }

        public Task StartAsync(string exePath, CancellationToken ct)
        {
            if (Failure is not null)
            {
                throw Failure;
            }
            Started = exePath;
            return _exited.Task;
        }

        public void Exit() => _exited.TrySetResult();
    }
}
