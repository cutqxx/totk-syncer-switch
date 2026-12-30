namespace TotkSync.App.Pages.Settings;

public static class AboutPresenter
{
    private const string AppName = "TotK Save Sync";
    private const string LocalBuild = "0.0.0-dev";

    /// <param name="informationalVersion">"1.0.42+commit" for a release, "0.0.0-dev+commit" for a local build.</param>
    public static string Title(string? informationalVersion)
    {
        var version = informationalVersion?.Split('+')[0] ?? "";
        return version switch
        {
            "" => AppName,
            LocalBuild => $"{AppName} (local build)",
            _ => $"{AppName} {version}",
        };
    }
}
