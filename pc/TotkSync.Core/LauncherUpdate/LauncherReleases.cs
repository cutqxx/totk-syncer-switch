using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using TotkSync.Core.Recomp;

namespace TotkSync.Core.LauncherUpdate;

/// <param name="Sha256">Lowercase hex of TotkSync.exe.</param>
public sealed record LauncherRelease(RecompVersion Version, long Size, string Sha256)
{
    public Uri DownloadUrl => new($"{GitHubLauncherReleases.ReleasesUrl}/download/v{Version}/TotkSync.exe");

    public Uri PageUrl => new($"{GitHubLauncherReleases.ReleasesUrl}/tag/v{Version}");
}

public abstract record LauncherReleaseLookup
{
    private LauncherReleaseLookup()
    {
    }

    public sealed record Found(LauncherRelease Release) : LauncherReleaseLookup;

    public sealed record Failed(string Reason) : LauncherReleaseLookup;
}

public interface ILauncherReleaseSource
{
    Task<LauncherReleaseLookup> GetLatestAsync(CancellationToken ct);
}

/// <summary>
/// Reads update.json of the newest launcher release (.github/workflows/launcher.yml writes it). It is a plain file
/// download, so the GitHub API limit of 60 requests an hour does not apply.
/// </summary>
public sealed partial class GitHubLauncherReleases(HttpClient http) : ILauncherReleaseSource
{
    public const string ReleasesUrl = "https://github.com/cutqxx/totk-syncer-switch/releases";
    public static readonly Uri LatestUrl = new($"{ReleasesUrl}/latest/download/update.json");

    public async Task<LauncherReleaseLookup> GetLatestAsync(CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("TotkSync", "1"));
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new LauncherReleaseLookup.Failed("there is no published release");
            }
            return response.IsSuccessStatusCode
                ? Parse(await response.Content.ReadAsByteArrayAsync(ct))
                : new LauncherReleaseLookup.Failed($"GitHub answered HTTP {(int)response.StatusCode}");
        }
        catch (Exception error) when (error is HttpRequestException or IOException
                                      || (error is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return new LauncherReleaseLookup.Failed($"GitHub is not reachable: {error.Message}");
        }
    }

    /// <summary>Reads update.json; public for the tests.</summary>
    public static LauncherReleaseLookup Parse(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && RecompVersion.TryParse(StringOf(root, "version")) is { } version
                && root.TryGetProperty("size", out var sizeValue) && sizeValue.ValueKind == JsonValueKind.Number
                && sizeValue.TryGetInt64(out var size) && size > 0
                && StringOf(root, "sha256") is { } sha256 && Sha256Pattern().IsMatch(sha256))
            {
                return new LauncherReleaseLookup.Found(new LauncherRelease(version, size, sha256.ToLowerInvariant()));
            }
        }
        catch (JsonException)
        {
            // Answered below, like any other unusable update.json.
        }
        return new LauncherReleaseLookup.Failed("the release has an unreadable update.json");
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Pattern();
}
