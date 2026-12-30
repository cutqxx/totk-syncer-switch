using System.Text;

namespace TotkSync.Core.Settings;

/// <param name="Sky">The launcher's sky: "day", "sunset", "night", or null (and anything unknown) to follow the clock.</param>
/// <param name="AnimateBackground">
/// Whether the sky behind the pages moves: true or false as the user chose, null to follow the Windows
/// animation effects setting.
/// </param>
public sealed record LauncherSettings(
    string? GameDir = null,
    string? SaveDir = null,
    int Port = LauncherSettings.DefaultPort,
    string? Token = null,
    int KeepBackups = LauncherSettings.DefaultKeepBackups,
    string? Sky = null,
    bool? AnimateBackground = null)
{
    public const int DefaultPort = 8765;
    public const int DefaultKeepBackups = 20;

    private bool PrintMembers(StringBuilder builder)
    {
        var token = Token is null ? "null" : "***";
        builder.Append($"GameDir = {GameDir}, SaveDir = {SaveDir}, Port = {Port}, Token = {token}, KeepBackups = {KeepBackups}, ");
        builder.Append($"Sky = {Sky}, AnimateBackground = {AnimateBackground}");
        return true;
    }
}
