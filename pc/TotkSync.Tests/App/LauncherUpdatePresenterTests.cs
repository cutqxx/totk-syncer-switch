using TotkSync.App.Pages.Home;
using TotkSync.Core.LauncherUpdate;
using TotkSync.Core.Recomp;

namespace TotkSync.Tests.App;

public sealed class LauncherUpdatePresenterTests
{
    private static readonly LauncherRelease Release = new(new RecompVersion(1, 0, 6), 80L << 20, "");

    [Fact]
    public void An_available_update_shows_the_card_with_the_button_and_the_last_error()
    {
        var model = LauncherUpdatePresenter.From(new LauncherUpdateStatus.Available(Release), "connection lost");

        Assert.Equal(("Launcher update 1.0.6 is available", true, true, "connection lost"),
            (model.Title, model.IsCardVisible, model.CanUpdate, model.Error));
    }

    [Fact]
    public void A_download_shows_its_progress_instead_of_the_button()
    {
        var model = LauncherUpdatePresenter.From(new LauncherUpdateStatus.Downloading(Release, 20L << 20), "");

        Assert.Equal((true, false, true, 25d, "25% (20 of 80 MB)", false),
            (model.IsCardVisible, model.CanUpdate, model.IsDownloading, model.Percent, model.ProgressText, model.CanCheck));
    }

    public static TheoryData<LauncherUpdateStatus, string, bool> OnlyInAbout => new()
    {
        { new LauncherUpdateStatus.Checking(), "Checking for updates…", false },
        { new LauncherUpdateStatus.UpToDate(), "Up to date", true },
        { new LauncherUpdateStatus.CheckFailed("no network"), "Couldn't check for updates: no network", true },
        { new LauncherUpdateStatus.Skipped(Release), "Version 1.0.6 didn't open on this PC. Waiting for the next release.", true },
    };

    [Theory]
    [MemberData(nameof(OnlyInAbout))]
    public void Everything_else_stays_off_the_home_page(LauncherUpdateStatus status, string about, bool canCheck)
    {
        var model = LauncherUpdatePresenter.From(status, "");

        Assert.Equal((false, about, canCheck), (model.IsCardVisible, model.AboutText, model.CanCheck));
    }
}
