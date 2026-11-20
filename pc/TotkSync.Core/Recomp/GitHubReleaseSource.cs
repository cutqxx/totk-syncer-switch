using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TotkSync.Core.Recomp;

/// <param name="Sha256">Lowercase hex from the asset's "digest"; null when GitHub gave none (the download is then refused).</param>
public sealed record RecompRelease(RecompVersion Version, string AssetName, Uri DownloadUrl, long Size, string? Sha256, Uri? PageUrl);

public abstract record ReleaseLookup
{
    private ReleaseLookup()
    {
    }

    public sealed record Found(RecompRelease Release) : ReleaseLookup;

    public sealed record Failed(string Reason) : ReleaseLookup;
}

public interface IRecompReleaseSource
{
    Task<ReleaseLookup> GetLatestAsync(CancellationToken ct);
}

/// <summary>
/// GET /repos/valentderah/totk-pc-recomp/releases/latest (the newest release that is neither a draft nor a
/// prerelease) and its TotK-Setup-&lt;version&gt;-windows.zip asset.
/// </summary>
public sealed partial class GitHubReleaseSource(HttpClient http) : IRecompReleaseSource
{
    public static readonly Uri LatestReleaseUrl = new("https://api.github.com/repos/valentderah/totk-pc-recomp/releases/latest");
    private const string UserAgent = "TotkSync";

    public async Task<ReleaseLookup> GetLatestAsync(CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue(UserAgent, "1"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                return new ReleaseLookup.Failed(DescribeStatus(response));
            }
            return Parse(await response.Content.ReadAsByteArrayAsync(ct));
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new ReleaseLookup.Failed($"GitHub is not reachable: {error.Message}");
        }
    }

    /// <summary>Reads a GitHub "release" object; public for the tests.</summary>
    public static ReleaseLookup Parse(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var tag = StringOf(root, "tag_name");
            if (RecompVersion.TryParse(tag) is not { } version)
            {
                return new ReleaseLookup.Failed($"the latest release has an unexpected tag \"{tag}\"");
            }
            var asset = FindWindowsAsset(root, version);
            if (asset is null)
            {
                return new ReleaseLookup.Failed($"the release {version} has no Windows build");
            }
            return new ReleaseLookup.Found(asset with { PageUrl = UriOf(StringOf(root, "html_url")) });
        }
        catch (JsonException error)
        {
            return new ReleaseLookup.Failed($"GitHub sent an unexpected answer: {error.Message}");
        }
    }

    private static RecompRelease? FindWindowsAsset(JsonElement root, RecompVersion version)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        var expected = $"TotK-Setup-{version}-windows.zip";
        var candidates = assets.EnumerateArray()
            .Select(asset => (Name: StringOf(asset, "name") ?? "", Asset: asset))
            .Where(item => WindowsZipPattern().IsMatch(item.Name))
            .OrderByDescending(item => item.Name == expected)
            .ToList();
        if (candidates.Count == 0 || UriOf(StringOf(candidates[0].Asset, "browser_download_url")) is not { } url)
        {
            return null;
        }
        var (name, element) = candidates[0];
        var size = element.TryGetProperty("size", out var sizeValue) && sizeValue.TryGetInt64(out var bytes) ? bytes : 0;
        return new RecompRelease(version, name, url, size, Sha256Of(StringOf(element, "digest")), null);
    }

    private static string? Sha256Of(string? digest)
    {
        const string prefix = "sha256:";
        if (digest is null || !digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        var hex = digest[prefix.Length..].ToLowerInvariant();
        return Sha256Pattern().IsMatch(hex) ? hex : null;
    }

    private static string DescribeStatus(HttpResponseMessage response)
    {
        return response.StatusCode switch
        {
            HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests => "GitHub limits how often it can be asked: try again in an hour",
            HttpStatusCode.NotFound => "the recomp has no published release",
            var code => $"GitHub answered HTTP {(int)code}",
        };
    }

    private static string? StringOf(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static Uri? UriOf(string? text)
    {
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
    }

    [GeneratedRegex(@"^TotK-Setup-[0-9A-Za-z.+_-]+-windows\.zip$")]
    private static partial Regex WindowsZipPattern();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Pattern();
}
