using System.Diagnostics;

namespace TotkSync.Core.LauncherUpdate;

public interface ILauncherChild
{
    /// <summary>False when it still runs after the timeout.</summary>
    bool WaitForExit(TimeSpan timeout);

    void Kill();
}

public interface ILauncherProcesses
{
    bool WaitForExit(int processId, TimeSpan timeout);

    /// <summary>Throws Win32Exception or IOException when Windows can't start it.</summary>
    ILauncherChild Start(string exe, params IReadOnlyList<string> arguments);
}

public sealed class LauncherProcesses : ILauncherProcesses
{
    public bool WaitForExit(int processId, TimeSpan timeout)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.WaitForExit(timeout);
        }
        catch (ArgumentException)
        {
            return true; /* no such process: it has already exited */
        }
    }

    public ILauncherChild Start(string exe, params IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo(exe, arguments) { WorkingDirectory = Path.GetDirectoryName(exe)! };
        return new Child(Process.Start(info) ?? throw new IOException($"Windows did not start {exe}"));
    }

    private sealed class Child(Process process) : ILauncherChild
    {
        public bool WaitForExit(TimeSpan timeout) => process.WaitForExit(timeout);

        public void Kill()
        {
            try
            {
                process.Kill();
                process.WaitForExit(TimeSpan.FromSeconds(5));
            }
            catch (InvalidOperationException)
            {
                // It exited on its own in the meantime.
            }
        }
    }
}
