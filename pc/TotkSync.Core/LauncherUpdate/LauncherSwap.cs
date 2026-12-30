using System.ComponentModel;
using TotkSync.Core.Recomp;

namespace TotkSync.Core.LauncherUpdate;

public enum SwapOutcome
{
    Updated,
    RolledBack,
    NotReplaced,
    OldLauncherStillRuns,
}

/// <summary>
/// The swap helper: waits for the old launcher to end, puts the new .exe in its place, starts it and waits for it to
/// open. If anything goes wrong, the old .exe comes back and is started.
/// </summary>
public sealed class LauncherSwap(ILauncherProcesses processes, LauncherUpdateStore store, Action<TimeSpan> sleep)
{
    public static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(250);
    private const int MoveAttempts = 40; /* 10 s: antivirus may hold a fresh .exe for a moment */

    public SwapOutcome Run(SwapRequest request)
    {
        if (!processes.WaitForExit(request.OldProcessId, CloseTimeout))
        {
            store.LeaveNotice($"The update to {request.Version} was not installed: the launcher did not close in time.");
            return SwapOutcome.OldLauncherStillRuns;
        }
        var spare = request.Target + ".old";
        try
        {
            Replace(request, spare);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            store.LeaveNotice($"Couldn't install the update to {request.Version}: {error.Message}");
            BringBack(request.Target, spare);
            return SwapOutcome.NotReplaced;
        }
        if (Opens(request.Target))
        {
            RecompSetupFiles.DeleteQuietly(spare);
            return SwapOutcome.Updated;
        }
        store.Skip(request.Version);
        store.LeaveNotice($"Version {request.Version} didn't open, so the previous version is back. The next release will be offered as usual.");
        BringBack(request.Target, spare);
        return SwapOutcome.RolledBack;
    }

    private void Replace(SwapRequest request, string spare)
    {
        if (!File.Exists(request.Target))
        {
            throw new FileNotFoundException($"{request.Target} is gone");
        }
        var incoming = request.Target + ".new";
        try
        {
            File.Delete(spare); /* a stale one must never be "brought back" */
            File.Copy(request.NewExe, incoming, overwrite: true);
            Move(request.Target, spare);
            Move(incoming, request.Target);
        }
        finally
        {
            RecompSetupFiles.DeleteQuietly(incoming);
        }
    }

    private bool Opens(string exe)
    {
        RecompSetupFiles.DeleteQuietly(store.StartedMarker);
        ILauncherChild child;
        try
        {
            child = processes.Start(exe, LauncherArguments.Updated());
        }
        catch (Exception error) when (error is Win32Exception or IOException)
        {
            return false;
        }
        for (var waited = TimeSpan.Zero; waited < OpenTimeout; waited += Poll)
        {
            if (File.Exists(store.StartedMarker))
            {
                RecompSetupFiles.DeleteQuietly(store.StartedMarker);
                return true;
            }
            if (child.WaitForExit(TimeSpan.Zero))
            {
                return false;
            }
            sleep(Poll);
        }
        child.Kill();
        return false;
    }

    private void BringBack(string target, string spare)
    {
        try
        {
            if (File.Exists(spare))
            {
                Move(spare, target);
            }
            processes.Start(target);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            store.LeaveNotice($"The update failed and the previous launcher could not be started: {error.Message} It may be saved as {spare}.");
        }
    }

    private void Move(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(from, to, overwrite: true);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException && attempt < MoveAttempts)
            {
                sleep(Poll);
            }
        }
    }
}
