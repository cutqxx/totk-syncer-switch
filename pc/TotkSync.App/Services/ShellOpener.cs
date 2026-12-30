using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using TotkSync.Core.Settings;

namespace TotkSync.App.Services;

public sealed class ShellOpener
{
    private const string NetworkSettingsUri = "ms-settings:network-status";

    public Task<string?> OpenFolderAsync(string dir)
    {
        return Task.Run(() => OpenExisting(dir));
    }

    public Task<string?> OpenAppDataFolderAsync(AppDataPaths paths)
    {
        return Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(paths.Root);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return $"Couldn't create {paths.Root}: {error.Message}";
            }
            return OpenExisting(paths.Root);
        });
    }

    public void OpenWebPage(Uri page)
    {
        try
        {
            Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            // No browser is set up; nothing else in the launcher depends on the page.
        }
    }

    public string? OpenNetworkSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo(NetworkSettingsUri) { UseShellExecute = true })?.Dispose();
            return null;
        }
        catch (Win32Exception error)
        {
            return $"Couldn't open network settings: {error.Message}";
        }
    }

    private static string? OpenExisting(string dir)
    {
        if (!Directory.Exists(dir))
        {
            return $"Folder not found: {dir}";
        }
        try
        {
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true })?.Dispose();
            return null;
        }
        catch (Win32Exception error)
        {
            return $"Couldn't open {dir}: {error.Message}";
        }
    }
}
