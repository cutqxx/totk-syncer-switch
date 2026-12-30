using System.Net;
using System.Text;
using TotkSync.Core.LauncherUpdate;
using TotkSync.Core.Recomp;

namespace TotkSync.Tests.Core.LauncherUpdate;

public sealed class GitHubLauncherReleasesTests
{
    private static readonly string Hash = new('a', 64);

    private static string Json(string version = "1.0.7", string size = "123", string? sha256 = null) =>
        $$"""{ "version": "{{version}}", "size": {{size}}, "sha256": "{{sha256 ?? Hash}}", "commit": "abc" }""";

    [Fact]
    public void Update_json_names_the_release_and_where_its_files_are()
    {
        var found = Assert.IsType<LauncherReleaseLookup.Found>(GitHubLauncherReleases.Parse(Encoding.UTF8.GetBytes(Json())));

        Assert.Equal(new LauncherRelease(new RecompVersion(1, 0, 7), 123, Hash), found.Release);
        Assert.Equal("https://github.com/cutqxx/totk-syncer-switch/releases/download/v1.0.7/TotkSync.exe", found.Release.DownloadUrl.AbsoluteUri);
        Assert.Equal("https://github.com/cutqxx/totk-syncer-switch/releases/tag/v1.0.7", found.Release.PageUrl.AbsoluteUri);
    }

    public static TheoryData<string> Unusable => new()
    {
        "", "[]", "{}", "<html>", Json(version: "latest"), Json(size: "0"), Json(size: "-5"), Json(size: "1.5"),
        Json(size: "null"), Json(sha256: "abc"), Json(sha256: new string('z', 64)),
    };

    [Theory]
    [MemberData(nameof(Unusable))]
    public void An_unusable_update_json_is_a_failed_check(string json)
    {
        var failed = Assert.IsType<LauncherReleaseLookup.Failed>(GitHubLauncherReleases.Parse(Encoding.UTF8.GetBytes(json)));

        Assert.Equal("the release has an unreadable update.json", failed.Reason);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "there is no published release")]
    [InlineData(HttpStatusCode.BadGateway, "GitHub answered HTTP 502")]
    public async Task An_http_error_is_a_failed_check(HttpStatusCode code, string reason)
    {
        using var http = new HttpClient(new Handler(_ => new HttpResponseMessage(code)));

        var failed = Assert.IsType<LauncherReleaseLookup.Failed>(await new GitHubLauncherReleases(http).GetLatestAsync(default));

        Assert.Equal(reason, failed.Reason);
    }

    [Fact]
    public async Task The_latest_release_is_read_without_the_github_api()
    {
        Uri? asked = null;
        using var http = new HttpClient(new Handler(request =>
        {
            asked = request.RequestUri;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Json()) };
        }));

        Assert.IsType<LauncherReleaseLookup.Found>(await new GitHubLauncherReleases(http).GetLatestAsync(default));
        Assert.Equal("https://github.com/cutqxx/totk-syncer-switch/releases/latest/download/update.json", asked!.AbsoluteUri);
    }

    [Fact]
    public async Task No_network_is_a_failed_check()
    {
        using var http = new HttpClient(new Handler(_ => throw new HttpRequestException("no network")));

        var failed = Assert.IsType<LauncherReleaseLookup.Failed>(await new GitHubLauncherReleases(http).GetLatestAsync(default));

        Assert.Equal("GitHub is not reachable: no network", failed.Reason);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }
}
