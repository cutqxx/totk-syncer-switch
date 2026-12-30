using TotkSync.Core.LauncherUpdate;

namespace TotkSync.App;

public static class Program
{
    /// <summary>The swap helper runs before any WPF code, so a release with a broken window can still be rolled back.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        if (LauncherArguments.ParseSwap(args, Environment.ProcessPath) is { } swap)
        {
            var updatesDir = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(swap.NewExe))!;
            var outcome = new LauncherSwap(new LauncherProcesses(), new LauncherUpdateStore(updatesDir), Thread.Sleep).Run(swap);
            return outcome == SwapOutcome.Updated ? 0 : 1;
        }
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
