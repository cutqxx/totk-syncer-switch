using TotkSync.App.Pages.Settings;

namespace TotkSync.Tests.App;

public class AboutPresenterTests
{
    [Theory]
    [InlineData("1.0.42+fcf2353", "TotK Save Sync 1.0.42")]
    [InlineData("1.0.42", "TotK Save Sync 1.0.42")]
    [InlineData("0.0.0-dev+fcf2353", "TotK Save Sync (local build)")]
    [InlineData("", "TotK Save Sync")]
    [InlineData(null, "TotK Save Sync")]
    public void Title_names_the_release_or_says_it_is_a_local_build(string? version, string expected)
    {
        Assert.Equal(expected, AboutPresenter.Title(version));
    }
}
