using System.Text.Json;

namespace TotkSync.Core.Recomp;

/// <summary>What the recomp installer left in the game folder.</summary>
public static class InstalledRecomp
{
    public const string InstallManifest = "totk-install.json";
    public static readonly string RebuildFile = Path.Combine("build-cache", "rebuild.txt");

    /// <summary>"release" of &lt;game_dir&gt;/totk-install.json; null when the file, the field or the version is missing.</summary>
    public static RecompVersion? ReadVersion(string? gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir))
        {
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(gameDir, InstallManifest)));
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty("release", out var release)
                   && release.ValueKind == JsonValueKind.String
                ? RecompVersion.TryParse(release.GetString())
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Folders the installed game still needs: the installer writes the path of its own unpacked folder into
    /// build-cache/rebuild.txt to rebuild the game later. Every line that names an existing folder counts.
    /// </summary>
    public static IReadOnlyList<string> FoldersUsedForRebuild(string? gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir))
        {
            return [];
        }
        try
        {
            return File.ReadAllLines(Path.Combine(gameDir, RebuildFile))
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && Path.IsPathFullyQualified(line) && Directory.Exists(line))
                .Select(Path.GetFullPath)
                .ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
