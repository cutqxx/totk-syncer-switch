using System.IO.Compression;
using System.Text;
using TotkSync.Core.Recomp;
using TotkSync.Tests.Support;

namespace TotkSync.Tests.Core.Recomp;

public sealed class RecompVersionTests
{
    [Theory]
    [InlineData("v0.4.1", 0, 4, 1)]
    [InlineData("0.4.1+6151ac4f", 0, 4, 1)]
    [InlineData("0.3.13", 0, 3, 13)]
    [InlineData(" V1.0.0-rc1 ", 1, 0, 0)]
    public void Tags_and_install_releases_are_read_as_three_numbers(string text, int major, int minor, int patch)
    {
        Assert.Equal(new RecompVersion(major, minor, patch), RecompVersion.TryParse(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("0.4")]
    [InlineData("0.4.1.2")]
    [InlineData("0.4.x")]
    [InlineData("0.-4.1")]
    public void Anything_else_is_not_a_version(string? text)
    {
        Assert.Null(RecompVersion.TryParse(text));
    }

    [Fact]
    public void Versions_compare_number_by_number()
    {
        Assert.True(RecompVersion.TryParse("0.4.10") > RecompVersion.TryParse("0.4.9"));
        Assert.True(RecompVersion.TryParse("0.4.1") > RecompVersion.TryParse("0.3.13"));
        Assert.True(RecompVersion.TryParse("1.0.0") > RecompVersion.TryParse("0.99.99"));
        Assert.Equal(RecompVersion.TryParse("v0.4.1"), RecompVersion.TryParse("0.4.1+6151ac4f"));
    }
}

public sealed class InstalledRecompTests : IDisposable
{
    private readonly TempDir _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_installed_version_comes_from_totk_install_json()
    {
        File.WriteAllText(_temp.Combine("totk-install.json"), """{ "format": 1, "release": "0.4.1+6151ac4f", "version": "1.4.3" }""");

        Assert.Equal(new RecompVersion(0, 4, 1), InstalledRecomp.ReadVersion(_temp.Path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{ not json")]
    [InlineData("""{ "format": 1 }""")]
    [InlineData("""{ "release": 41 }""")]
    [InlineData("""["release"]""")]
    public void No_file_no_field_or_a_broken_file_is_an_unknown_version(string? content)
    {
        if (content is not null)
        {
            File.WriteAllText(_temp.Combine("totk-install.json"), content);
        }

        Assert.Null(InstalledRecomp.ReadVersion(_temp.Path));
        Assert.Null(InstalledRecomp.ReadVersion(null));
    }

    [Fact]
    public void Folders_named_in_rebuild_txt_that_exist_are_the_ones_the_game_still_uses()
    {
        var setup = Directory.CreateDirectory(_temp.Combine("TotK-Setup-0.4.1-windows")).FullName;
        Directory.CreateDirectory(_temp.Combine("build-cache"));
        File.WriteAllLines(_temp.Combine("build-cache", "rebuild.txt"),
            [Path.Combine(setup, "python", "pythonw.exe"), "-c", "import runpy", setup, "--root", setup, "--rebuild", _temp.Combine("gone")]);

        Assert.Equal([setup, setup], InstalledRecomp.FoldersUsedForRebuild(_temp.Path));
    }
}

public sealed class GitHubReleaseSourceTests
{
    private static byte[] Fixture => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "github-release-latest.json"));

    [Fact]
    public void The_real_latest_release_answer_gives_the_windows_zip_with_its_checksum()
    {
        var release = Assert.IsType<ReleaseLookup.Found>(GitHubReleaseSource.Parse(Fixture)).Release;

        Assert.Equal(new RecompVersion(0, 4, 1), release.Version);
        Assert.Equal("TotK-Setup-0.4.1-windows.zip", release.AssetName);
        Assert.Equal("https://github.com/valentderah/totk-pc-recomp/releases/download/v0.4.1/TotK-Setup-0.4.1-windows.zip", release.DownloadUrl.ToString());
        Assert.Equal(166031600, release.Size);
        Assert.Equal("5b1ebd4285167e80ec0a7ee2a5c0ec85540cbeea8c83234067a76f83f7a33ee8", release.Sha256);
        Assert.Equal("https://github.com/valentderah/totk-pc-recomp/releases/tag/v0.4.1", release.PageUrl?.ToString());
    }

    [Fact]
    public void A_release_without_a_windows_zip_is_a_failed_check()
    {
        var json = """{ "tag_name": "v0.5.0", "assets": [ { "name": "TotK-Setup-0.5.0-x86_64.AppImage", "browser_download_url": "https://example.test/a" } ] }""";

        var failed = Assert.IsType<ReleaseLookup.Failed>(GitHubReleaseSource.Parse(Encoding.UTF8.GetBytes(json)));

        Assert.Equal("the release 0.5.0 has no Windows build", failed.Reason);
    }

    [Fact]
    public void A_missing_or_odd_digest_leaves_the_checksum_empty()
    {
        var json = """{ "tag_name": "v0.5.0", "assets": [ { "name": "TotK-Setup-0.5.0-windows.zip", "size": 10, "digest": "md5:abc", "browser_download_url": "https://example.test/z.zip" } ] }""";

        var release = Assert.IsType<ReleaseLookup.Found>(GitHubReleaseSource.Parse(Encoding.UTF8.GetBytes(json))).Release;

        Assert.Null(release.Sha256);
    }

    [Theory]
    [InlineData("""{ "tag_name": "nightly", "assets": [] }""", "the latest release has an unexpected tag \"nightly\"")]
    [InlineData("""{ "tag_name": "v0.5.0", "assets": [ { "name": "TotK-Setup-0.5.0-windows.zip", "browser_download_url": "http://insecure.test/z.zip" } ] }""", "the release 0.5.0 has no Windows build")]
    public void Odd_answers_are_failed_checks(string json, string reason)
    {
        Assert.Equal(reason, Assert.IsType<ReleaseLookup.Failed>(GitHubReleaseSource.Parse(Encoding.UTF8.GetBytes(json))).Reason);
    }

    [Theory]
    [InlineData(403, "GitHub limits how often it can be asked: try again in an hour")]
    [InlineData(429, "GitHub limits how often it can be asked: try again in an hour")]
    [InlineData(404, "the recomp has no published release")]
    [InlineData(502, "GitHub answered HTTP 502")]
    public async Task Http_refusals_say_why(int code, string reason)
    {
        using var http = new HttpClient(new FixedHandler((System.Net.HttpStatusCode)code, ""));

        var failed = Assert.IsType<ReleaseLookup.Failed>(await new GitHubReleaseSource(http).GetLatestAsync(CancellationToken.None));

        Assert.Equal(reason, failed.Reason);
    }

    [Fact]
    public async Task The_request_names_the_app_and_asks_for_the_github_json()
    {
        var handler = new FixedHandler(System.Net.HttpStatusCode.OK, Encoding.UTF8.GetString(Fixture));
        using var http = new HttpClient(handler);

        Assert.IsType<ReleaseLookup.Found>(await new GitHubReleaseSource(http).GetLatestAsync(CancellationToken.None));

        Assert.Equal(GitHubReleaseSource.LatestReleaseUrl, handler.LastRequest!.RequestUri);
        Assert.Equal("TotkSync/1", handler.LastRequest.Headers.UserAgent.ToString());
        Assert.Contains("application/vnd.github+json", handler.LastRequest.Headers.Accept.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_network_is_a_failed_check()
    {
        using var http = new HttpClient(new ThrowingHandler());

        var failed = Assert.IsType<ReleaseLookup.Failed>(await new GitHubReleaseSource(http).GetLatestAsync(CancellationToken.None));

        Assert.StartsWith("GitHub is not reachable: ", failed.Reason, StringComparison.Ordinal);
    }

    private sealed class FixedHandler(System.Net.HttpStatusCode code, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            throw new HttpRequestException("No such host is known.");
        }
    }
}

public sealed class RecompSetupFilesTests : IDisposable
{
    private readonly TempDir _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Recomp => Directory.CreateDirectory(_temp.Combine("recomp")).FullName;

    public static string MakeZip(string path, params (string Name, string Content)[] entries)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(content);
        }
        return path;
    }

    public static string MakeSetupZip(string path, string version = "0.4.2")
    {
        var top = $"TotK-Setup-{version}-windows";
        return MakeZip(path, ($"{top}/TotK-Setup.exe", "MZ"), ($"{top}/VERSION", version), ($"{top}/python/pythonw.exe", "MZ"));
    }

    [Fact]
    public void A_good_archive_is_unpacked_into_its_own_folder_and_names_the_installer()
    {
        var zip = MakeSetupZip(_temp.Combine("a.zip"));

        var exe = RecompSetupFiles.Extract(zip, Recomp);

        Assert.Equal(Path.Combine(Recomp, "TotK-Setup-0.4.2-windows", "TotK-Setup.exe"), exe);
        Assert.Equal("0.4.2", File.ReadAllText(Path.Combine(Recomp, "TotK-Setup-0.4.2-windows", "VERSION")));
        Assert.True(File.Exists(Path.Combine(Recomp, "TotK-Setup-0.4.2-windows", "python", "pythonw.exe")));
        Assert.Equal(["TotK-Setup-0.4.2-windows"], Directory.GetDirectories(Recomp).Select(Path.GetFileName));
    }

    public static TheoryData<(string, string)[], string> BadArchives => new()
    {
        { [("TotK-Setup-0.4.2-windows/TotK-Setup.exe", "MZ"), ("other/x.txt", "x")], "the archive is not a single TotK-Setup-<version>-windows folder" },
        { [("TotK-Setup.exe", "MZ")], "the archive is not a single TotK-Setup-<version>-windows folder" },
        { [("Something-else/TotK-Setup.exe", "MZ")], "the archive is not a single TotK-Setup-<version>-windows folder" },
        { [("TotK-Setup-0.4.2-windows/../../evil.exe", "MZ")], "the archive has an unsafe path: TotK-Setup-0.4.2-windows/../../evil.exe" },
        { [("TotK-Setup-0.4.2-windows/VERSION", "0.4.2")], "the archive has no TotK-Setup-0.4.2-windows/TotK-Setup.exe" },
    };

    [Theory]
    [MemberData(nameof(BadArchives))]
    public void A_bad_archive_is_refused_and_leaves_nothing_behind((string, string)[] entries, string reason)
    {
        var zip = MakeZip(_temp.Combine("bad.zip"), entries);

        var error = Assert.Throws<InvalidDataException>(() => RecompSetupFiles.Extract(zip, Recomp));

        Assert.Equal(reason, error.Message);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Recomp));
        Assert.False(File.Exists(_temp.Combine("evil.exe")));
    }

    [Fact]
    public void Pruning_keeps_the_two_newest_installers_and_the_one_the_game_uses()
    {
        foreach (var version in new[] { "0.3.12", "0.3.13", "0.4.0", "0.4.1", "0.4.2" })
        {
            Directory.CreateDirectory(Path.Combine(Recomp, $"TotK-Setup-{version}-windows"));
        }
        Directory.CreateDirectory(Path.Combine(Recomp, "my-notes"));
        Directory.CreateDirectory(Path.Combine(Recomp, ".extracting-abc"));
        File.WriteAllText(Path.Combine(Recomp, "TotK-Setup-0.4.2-windows.zip.part"), "x");

        RecompSetupFiles.Prune(Recomp, Path.Combine(Recomp, "TotK-Setup-0.4.2-windows"), [Path.Combine(Recomp, "TotK-Setup-0.3.12-windows")]);

        Assert.Equal(
            ["TotK-Setup-0.3.12-windows", "TotK-Setup-0.4.1-windows", "TotK-Setup-0.4.2-windows", "my-notes"],
            Directory.GetDirectories(Recomp).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Empty(Directory.GetFiles(Recomp));
    }
}
