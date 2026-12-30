using TotkSync.Core.Game;
using TotkSync.Core.Recomp;

namespace TotkSync.Core.LauncherUpdate;

public abstract record LauncherUpdateStatus
{
    private LauncherUpdateStatus()
    {
    }

    public sealed record Checking : LauncherUpdateStatus;

    public sealed record UpToDate : LauncherUpdateStatus;

    public sealed record Available(LauncherRelease Release) : LauncherUpdateStatus;

    /// <summary>The newest release did not open on this PC and was rolled back.</summary>
    public sealed record Skipped(LauncherRelease Release) : LauncherUpdateStatus;

    public sealed record CheckFailed(string Reason) : LauncherUpdateStatus;

    public sealed record Downloading(LauncherRelease Release, long Received) : LauncherUpdateStatus;

    /// <summary>Downloaded and checked: the launcher only has to close, <see cref="LauncherHandover"/> does the rest.</summary>
    public sealed record ReadyToRestart(LauncherRelease Release, string NewExe) : LauncherUpdateStatus;
}

/// <summary>
/// The launcher's own updates (docs/specs/totk-launcher-update-spec.md): looks for a newer release at start, every
/// hour and on request; downloads it when the user asks.
/// </summary>
public sealed class LauncherUpdater(
    RecompVersion installed,
    string launcherExe,
    IGameProcess game,
    ILauncherReleaseSource releases,
    IFileDownloader downloader,
    LauncherUpdateStore store,
    TimeProvider time,
    Func<string, long>? freeBytesOf = null) : IDisposable
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);
    private const int SpaceFactor = 3; /* the download, the copy next to the old .exe, and some air */

    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private LauncherUpdateStatus _status = new LauncherUpdateStatus.Checking();
    private string _lastError = "";
    private CancellationTokenSource? _download;
    private ITimer? _timer;

    public event Action? Changed;

    public LauncherUpdateStatus Status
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

    public void Start()
    {
        store.DeleteDownloads();
        _timer = time.CreateTimer(_ => _ = CheckAsync(), null, TimeSpan.Zero, CheckInterval);
    }

    /// <summary>An offered update stays on screen while it is checked again and when that check fails.</summary>
    public async Task CheckAsync()
    {
        if (!TrySetFromCheck(new LauncherUpdateStatus.Checking(), keepOffer: true))
        {
            return;
        }
        var lookup = await releases.GetLatestAsync(_stop.Token);
        TrySetFromCheck(Judge(lookup), keepOffer: lookup is LauncherReleaseLookup.Failed);
    }

    public async Task UpdateAsync()
    {
        using var download = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        LauncherUpdateStatus.Available available;
        lock (_lock)
        {
            if (_status is not LauncherUpdateStatus.Available offered)
            {
                return;
            }
            available = offered;
            _status = new LauncherUpdateStatus.Downloading(offered.Release, 0);
            _lastError = "";
            _download = download;
        }
        Changed?.Invoke();
        LauncherUpdateStatus next = available;
        var error = "";
        try
        {
            error = await Task.Run(() => Refusal(available.Release)) ?? "";
            if (error.Length == 0)
            {
                next = new LauncherUpdateStatus.ReadyToRestart(available.Release, await DownloadAsync(available.Release, download.Token));
            }
        }
        catch (OperationCanceledException) when (download.IsCancellationRequested)
        {
            // Cancelled by the user: the update is simply offered again.
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or HttpRequestException
                                         or InvalidDataException or OperationCanceledException)
        {
            error = failure.Message;
        }
        lock (_lock)
        {
            _download = null;
            _status = next;
            _lastError = error;
        }
        Changed?.Invoke();
    }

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

    private LauncherUpdateStatus Judge(LauncherReleaseLookup lookup)
    {
        return lookup switch
        {
            LauncherReleaseLookup.Failed failed => new LauncherUpdateStatus.CheckFailed(failed.Reason),
            LauncherReleaseLookup.Found found when found.Release.Version <= installed => new LauncherUpdateStatus.UpToDate(),
            LauncherReleaseLookup.Found found when found.Release.Version == store.SkippedVersion => new LauncherUpdateStatus.Skipped(found.Release),
            LauncherReleaseLookup.Found found => new LauncherUpdateStatus.Available(found.Release),
            _ => throw new InvalidOperationException($"Unknown lookup {lookup}"),
        };
    }

    /// <summary>False when an update is under way: a check must not disturb it.</summary>
    private bool TrySetFromCheck(LauncherUpdateStatus status, bool keepOffer)
    {
        lock (_lock)
        {
            if (_status is LauncherUpdateStatus.Downloading or LauncherUpdateStatus.ReadyToRestart)
            {
                return false;
            }
            if (!(keepOffer && _status is LauncherUpdateStatus.Available))
            {
                _status = status;
            }
        }
        Changed?.Invoke();
        return true;
    }

    private string? Refusal(LauncherRelease release)
    {
        if (game.IsRunning())
        {
            return "Close TotK first, then update.";
        }
        var launcherDir = Path.GetDirectoryName(launcherExe)!;
        var probe = Path.Combine(launcherDir, $".totksync-write-test-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"The launcher can't write to its own folder {launcherDir}. Move TotkSync.exe to another folder and try again.";
        }
        Directory.CreateDirectory(store.Dir);
        var needed = release.Size * SpaceFactor;
        var free = new[] { launcherDir, store.Dir }.Min(freeBytesOf ?? FreeBytesOfDrive);
        return free < needed ? $"Not enough disk space: {needed >> 20} MB needed, {free >> 20} MB free." : null;
    }

    private async Task<string> DownloadAsync(LauncherRelease release, CancellationToken ct)
    {
        var exe = store.ExeOf(release.Version);
        var folder = Path.GetDirectoryName(exe)!;
        RecompSetupFiles.DeleteQuietly(folder);
        Directory.CreateDirectory(folder);
        var part = exe + ".part";
        RecompSetupFiles.DeleteQuietly(part);
        var shownPercent = 0L;
        try
        {
            await downloader.DownloadAsync(release.DownloadUrl, part, (received, _) =>
            {
                var percent = received * 100 / release.Size;
                if (percent != shownPercent)
                {
                    shownPercent = percent;
                    ShowProgress(release, received);
                }
            }, ct);
            if (new FileInfo(part).Length != release.Size || await Task.Run(() => RecompSetupFiles.Sha256OfFile(part), ct) != release.Sha256)
            {
                throw new InvalidDataException("The download is damaged, try again.");
            }
            File.Move(part, exe, overwrite: true);
            return exe;
        }
        catch
        {
            RecompSetupFiles.DeleteQuietly(folder);
            throw;
        }
    }

    private void ShowProgress(LauncherRelease release, long received)
    {
        lock (_lock)
        {
            _status = new LauncherUpdateStatus.Downloading(release, received);
        }
        Changed?.Invoke();
    }

    private static long FreeBytesOfDrive(string path) => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
}
