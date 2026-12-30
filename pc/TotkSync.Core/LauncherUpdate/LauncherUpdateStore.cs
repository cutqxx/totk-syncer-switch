using TotkSync.Core.Recomp;

namespace TotkSync.Core.LauncherUpdate;

/// <summary>
/// %LOCALAPPDATA%/TotkSync/updates: the downloaded launcher (one folder per version) and the notes the swap helper
/// leaves for the launcher that starts after it.
/// </summary>
public sealed class LauncherUpdateStore(string dir)
{
    public const string ExeName = "TotkSync.exe";

    private string NoticeFile => Path.Combine(dir, "notice.txt");

    private string SkippedFile => Path.Combine(dir, "skipped-version.txt");

    public string Dir => dir;

    /// <summary>The new launcher creates this file once its window is open.</summary>
    public string StartedMarker => Path.Combine(dir, "started.marker");

    public string ExeOf(RecompVersion version) => Path.Combine(dir, version.ToString(), ExeName);

    /// <summary>The version that did not open and was rolled back; it is not offered again.</summary>
    public RecompVersion? SkippedVersion => RecompVersion.TryParse(ReadQuietly(SkippedFile));

    public void Skip(RecompVersion version) => WriteQuietly(SkippedFile, version.ToString());

    /// <summary>What the next launcher shows on the Home page, once.</summary>
    public void LeaveNotice(string text) => WriteQuietly(NoticeFile, text);

    public string TakeNotice()
    {
        var text = ReadQuietly(NoticeFile)?.Trim() ?? "";
        RecompSetupFiles.DeleteQuietly(NoticeFile);
        return text;
    }

    /// <summary>Deletes downloaded launchers. The helper of the update just done may still run; its folder goes next time.</summary>
    public void DeleteDownloads()
    {
        if (!Directory.Exists(dir))
        {
            return;
        }
        foreach (var folder in Directory.GetDirectories(dir).Where(path => RecompVersion.TryParse(Path.GetFileName(path)) is not null))
        {
            RecompSetupFiles.DeleteQuietly(folder);
        }
    }

    private static string? ReadQuietly(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void WriteQuietly(string path, string text)
    {
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, text);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Only a note: bringing a working launcher back matters more.
        }
    }
}
