using System.ComponentModel;
using TotkSync.Core.Game;
using TotkSync.Core.Settings;

namespace TotkSync.Core.Recomp;

public abstract record UpdateStatus
{
    private UpdateStatus()
    {
    }

    public sealed record Checking : UpdateStatus;

    public sealed record Available(RecompVersion Installed, RecompRelease Release) : UpdateStatus;

    public sealed record UpToDate(RecompVersion Installed) : UpdateStatus;

    public sealed record CheckFailed(string Reason) : UpdateStatus;

    /// <summary>No readable totk-install.json in the game folder (or no game folder yet).</summary>
    public sealed record InstalledUnknown : UpdateStatus;

    public sealed record Downloading(RecompRelease Release, long Received, long Total) : UpdateStatus;

    /// <summary>Checking the download and unpacking it.</summary>
    public sealed record Preparing(RecompRelease Release) : UpdateStatus;

    public sealed record InstallerRunning(RecompRelease Release) : UpdateStatus;
}

/// <summary>
/// The "Update" button of the Play card (docs/specs/totk-recomp-update-spec.md): checks GitHub for a newer
/// totk-pc-recomp release at start, every 6 hours and after the installer closes; on request downloads the Windows
/// build, checks its SHA-256, unpacks it into %LOCALAPPDATA%\TotkSync\recomp and starts TotK-Setup.exe. The rest is the
/// installer's job.
/// </summary>
public sealed class RecompUpdater(
    SettingsSession settings,
    IGameProcess game,
    IRecompReleaseSource releases,
    IFileDownloader downloader,
    IInstallerRunner installer,
    string recompDir,
    TimeProvider time,
    Func<string, long>? freeBytesOf = null) : IDisposable
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);
    public const long MinFreeBytes = 1L << 30;
    private const int UnpackFactor = 5; /* the 160 MB archive unpacks to about 610 MB; archive + folder fit 5x */

    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private UpdateStatus _status = new UpdateStatus.Checking();
    private string _lastError = "";
    private CancellationTokenSource? _download;
    private ITimer? _timer;

    public event Action? Changed;

    public UpdateStatus Status
    {
        get
        {
            lock (_lock)
            {
                return _status;
            }
        }
    }

    /// <summary>Why the last update attempt stopped; empty when it did not fail.</summary>
    public string LastError
    {
        get
        {
            lock (_lock)
            {
                return _lastError;
            }
        }
    }

    public bool IsInstallerRunning => Status is UpdateStatus.InstallerRunning;

    /// <summary>First check now, then every <see cref="CheckInterval"/>; a new game folder is checked at once.</summary>
    public void Start()
    {
        _timer = time.CreateTimer(_ => _ = CheckAsync(), null, TimeSpan.Zero, CheckInterval);
        settings.Changed += () => _ = CheckAsync();
    }

    public async Task CheckAsync()
    {
        if (!TryEnterCheck())
        {
            return;
        }
        var installed = InstalledRecomp.ReadVersion(settings.Current.GameDir);
        if (installed is null)
        {
            Set(new UpdateStatus.InstalledUnknown());
            return;
        }
        var lookup = await releases.GetLatestAsync(_stop.Token);
        Set(lookup switch
        {
            ReleaseLookup.Found found when found.Release.Version > installed.Value => new UpdateStatus.Available(installed.Value, found.Release),
            ReleaseLookup.Found => new UpdateStatus.UpToDate(installed.Value),
            ReleaseLookup.Failed failed => new UpdateStatus.CheckFailed(failed.Reason),
            _ => throw new InvalidOperationException($"Unknown lookup {lookup}"),
        });
    }

    public async Task UpdateAsync()
    {
        if (Status is not UpdateStatus.Available available)
        {
            return;
        }
        var release = available.Release;
        var refusal = RefuseBeforeDownload(release);
        if (refusal is not null)
        {
            Fail(available, refusal);
            return;
        }
        using var download = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        lock (_lock)
        {
            _download = download;
            _lastError = "";
        }
        try
        {
            var exe = await DownloadAndUnpackAsync(release, download.Token);
            if (exe is null)
            {
                Set(available);
                return;
            }
            Launch(available, exe);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or HttpRequestException
                                       or InvalidDataException or Win32Exception)
        {
            Fail(available, error.Message);
        }
        finally
        {
            lock (_lock)
            {
                _download = null;
            }
        }
    }

    /// <summary>Stops a running download; the partial file is deleted and the button offers the update again.</summary>
    public void Cancel()
    {
        lock (_lock)
        {
            _download?.Cancel();
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _stop.Cancel();
    }

    private bool TryEnterCheck()
    {
        lock (_lock)
        {
            if (_status is UpdateStatus.Downloading or UpdateStatus.Preparing or UpdateStatus.InstallerRunning)
            {
                return false;
            }
            _status = new UpdateStatus.Checking();
        }
        Changed?.Invoke();
        return true;
    }

    private string? RefuseBeforeDownload(RecompRelease release)
    {
        if (game.IsRunning())
        {
            return "Close TotK first, then update.";
        }
        if (release.Sha256 is null)
        {
            return "GitHub gave no checksum for this build, so it is not downloaded.";
        }
        Directory.CreateDirectory(recompDir);
        var needed = Math.Max(MinFreeBytes, release.Size * UnpackFactor);
        var free = (freeBytesOf ?? FreeBytesOfDrive)(recompDir);
        return free < needed ? $"Not enough disk space: {needed / (1024 * 1024)} MB needed, {free / (1024 * 1024)} MB free." : null;
    }

    /// <summary>The path of TotK-Setup.exe, or null when the download was cancelled.</summary>
    private async Task<string?> DownloadAndUnpackAsync(RecompRelease release, CancellationToken ct)
    {
        var zip = Path.Combine(recompDir, release.AssetName);
        var part = zip + ".part";
        RecompSetupFiles.DeleteQuietly(part);
        Set(new UpdateStatus.Downloading(release, 0, release.Size));
        var shownPercent = 0;
        try
        {
            await downloader.DownloadAsync(release.DownloadUrl, part, (received, total) =>
            {
                var size = total ?? release.Size;
                var percent = size > 0 ? (int)(Math.Min(received, size) * 100 / size) : 0;
                if (percent != shownPercent)
                {
                    shownPercent = percent;
                    Set(new UpdateStatus.Downloading(release, received, size));
                }
            }, ct);
        }
        catch (Exception error) when (error is OperationCanceledException || ct.IsCancellationRequested)
        {
            RecompSetupFiles.DeleteQuietly(part);
            return null;
        }
        catch
        {
            RecompSetupFiles.DeleteQuietly(part);
            throw;
        }
        Set(new UpdateStatus.Preparing(release));
        return await Task.Run(() => VerifyAndUnpack(release, part, zip), CancellationToken.None);
    }

    private string VerifyAndUnpack(RecompRelease release, string part, string zip)
    {
        RecompSetupFiles.DeleteQuietly(zip);
        File.Move(part, zip);
        try
        {
            if (RecompSetupFiles.Sha256OfFile(zip) != release.Sha256)
            {
                throw new InvalidDataException("Download is damaged, try again.");
            }
            return RecompSetupFiles.Extract(zip, recompDir);
        }
        finally
        {
            RecompSetupFiles.DeleteQuietly(zip);
        }
    }

    private void Launch(UpdateStatus.Available available, string exe)
    {
        if (game.IsRunning())
        {
            Fail(available, "Close TotK first, then update.");
            return;
        }
        var setupFolder = Path.GetDirectoryName(exe)!;
        RecompSetupFiles.Prune(recompDir, setupFolder, InstalledRecomp.FoldersUsedForRebuild(settings.Current.GameDir));
        var exited = installer.StartAsync(exe, _stop.Token);
        Set(new UpdateStatus.InstallerRunning(available.Release));
        _ = AfterInstallerAsync(exited);
    }

    private async Task AfterInstallerAsync(Task exited)
    {
        try
        {
            await exited;
        }
        catch (Exception error) when (error is OperationCanceledException or InvalidOperationException)
        {
            // The launcher is closing, or the process vanished: either way, look at what is installed now.
        }
        lock (_lock)
        {
            _status = new UpdateStatus.Checking();
        }
        if (!_stop.IsCancellationRequested)
        {
            await CheckAsync();
        }
    }

    private void Fail(UpdateStatus.Available available, string message)
    {
        lock (_lock)
        {
            _status = available;
            _lastError = message;
        }
        Changed?.Invoke();
    }

    private void Set(UpdateStatus status)
    {
        lock (_lock)
        {
            _status = status;
        }
        Changed?.Invoke();
    }

    private static long FreeBytesOfDrive(string path) => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
}
