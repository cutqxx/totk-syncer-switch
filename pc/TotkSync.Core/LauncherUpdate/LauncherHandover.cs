using System.ComponentModel;
using TotkSync.Core.Recomp;

namespace TotkSync.Core.LauncherUpdate;

/// <summary>
/// The last thing the old launcher does: starts the downloaded one as the swap helper. The launcher does not replace
/// itself while running, because a single-file .NET app may still load parts of itself from its .exe.
/// </summary>
public sealed class LauncherHandover(ILauncherProcesses processes, LauncherUpdateStore store)
{
    /// <summary>The helper waits for this process to end, so a helper that ends first is a build that doesn't run.</summary>
    public static readonly TimeSpan HelperProbe = TimeSpan.FromSeconds(3);

    public void Start(LauncherUpdateStatus.ReadyToRestart ready, string launcherExe, int processId)
    {
        var version = ready.Release.Version;
        try
        {
            var helper = processes.Start(ready.NewExe, LauncherArguments.Swap(processId, launcherExe, version));
            if (!helper.WaitForExit(HelperProbe))
            {
                return;
            }
            store.Skip(version);
            store.LeaveNotice($"Version {version} doesn't run on this PC. You still have the previous version.");
        }
        catch (Exception error) when (error is Win32Exception or IOException)
        {
            store.LeaveNotice($"Couldn't start the update to {version}: {error.Message}");
        }
        processes.Start(launcherExe);
    }
}
