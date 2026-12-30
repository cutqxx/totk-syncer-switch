using System.Windows;

namespace TotkSync.App.Services;

/// <summary>Closes the launcher the normal way: the main window's close runs the usual shutdown.</summary>
public sealed class AppCloser
{
    public void Close() => Application.Current.MainWindow?.Close();
}
