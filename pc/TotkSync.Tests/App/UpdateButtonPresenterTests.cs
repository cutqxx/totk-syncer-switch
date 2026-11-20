using TotkSync.App.Pages.Home;
using TotkSync.Core.Game;
using TotkSync.Core.Recomp;

namespace TotkSync.Tests.App;

public sealed class UpdateButtonPresenterTests
{
    private static readonly RecompVersion Installed = new(0, 4, 1);

    private static readonly RecompRelease Release = new(
        new RecompVersion(0, 4, 2), "TotK-Setup-0.4.2-windows.zip", new Uri("https://example.test/z.zip"), 166031600, "ab", null);

    [Fact]
    public void A_newer_release_is_an_active_button_naming_the_version_and_the_download()
    {
        var model = UpdateButtonPresenter.From(new UpdateStatus.Available(Installed, Release), "");

        Assert.Equal(("Update to 0.4.2", true), (model.Label, model.IsEnabled));
        Assert.Equal("Installed: 0.4.1. Download: 158 MB.", model.ToolTip);
        Assert.False(model.IsProgressVisible);
    }

    public static TheoryData<UpdateStatus, string, string> DisabledStates => new()
    {
        { new UpdateStatus.Checking(), "Checking for updates…", "" },
        { new UpdateStatus.UpToDate(Installed), "Up to date (0.4.1)", "" },
        { new UpdateStatus.CheckFailed("GitHub is not reachable: no network"), "Couldn't check for updates", "GitHub is not reachable: no network." },
        { new UpdateStatus.InstalledUnknown(), "Update unavailable", "The installed version is unknown: the game folder has no readable totk-install.json." },
        { new UpdateStatus.Preparing(Release), "Preparing the installer…", "Checking the download and unpacking it." },
        { new UpdateStatus.InstallerRunning(Release), "Installer is running", "Finish the 0.4.2 installer; the button checks again when it closes." },
    };

    [Theory]
    [MemberData(nameof(DisabledStates))]
    public void Every_other_state_is_a_disabled_button_that_says_why(UpdateStatus status, string label, string toolTip)
    {
        var model = UpdateButtonPresenter.From(status, "");

        Assert.Equal((label, false, toolTip), (model.Label, model.IsEnabled, model.ToolTip));
    }

    [Fact]
    public void A_download_shows_the_percent_and_the_megabytes()
    {
        var model = UpdateButtonPresenter.From(new UpdateStatus.Downloading(Release, 70L << 20, 158L << 20), "");

        Assert.Equal(("Downloading… 44%", false, true), (model.Label, model.IsEnabled, model.IsProgressVisible));
        Assert.Equal(44, model.Percent);
        Assert.Equal("44% (70 of 158 MB)", model.ProgressText);
    }

    [Fact]
    public void The_error_of_the_last_attempt_stays_under_the_button_until_the_next_attempt()
    {
        var model = UpdateButtonPresenter.From(new UpdateStatus.Available(Installed, Release), "Download is damaged, try again.");

        Assert.True(model.HasError);
        Assert.Equal("Download is damaged, try again.", model.Error);
        Assert.True(model.IsEnabled);
    }

    [Fact]
    public void While_the_installer_runs_play_waits()
    {
        var card = PlayCardPresenter.From(new PlayInputs(IsConfigured: true, IsSaveMissing: false, IsGameRunning: false, LaunchPhase.Idle, IsInstallerRunning: true));

        Assert.Equal(("Installing update…", false), (card.Label, card.IsEnabled));
        Assert.Equal("Play is available again when the installer closes.", card.Caption);
    }

    [Fact]
    public void Before_an_update_the_question_says_the_launcher_closes_for_the_installer()
    {
        var question = UpdateButtonPresenter.Confirmation(new UpdateStatus.Available(Installed, Release));

        Assert.NotNull(question);
        Assert.Equal("Update the TotK PC port to 0.4.2?", question.Title);
        Assert.Contains("downloads the update (158 MB)", question.Text);
        Assert.Contains("then closes and opens the TotK installer", question.Text);
        Assert.Contains("Start TotK Save Sync again when the installation is done.", question.Text);
        Assert.Equal("Download and install", question.Button);
    }

    [Fact]
    public void There_is_no_question_when_no_update_is_offered()
    {
        Assert.Null(UpdateButtonPresenter.Confirmation(new UpdateStatus.UpToDate(Installed)));
        Assert.Null(UpdateButtonPresenter.Confirmation(new UpdateStatus.InstallerRunning(Release)));
    }
}
