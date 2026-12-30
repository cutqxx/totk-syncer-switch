using TotkSync.App.Pages.Backups;
using TotkSync.Core.Backups;
using TotkSync.Core.Sync;

namespace TotkSync.Tests.App;

public class BackupPresenterTests
{
    private static BackupEntry Entry(string kind = "before-switch", long bytes = 19_200_000)
    {
        return new BackupEntry($"pc-20261103-142501-{kind}.zip", new DateTime(2026, 11, 3, 14, 25, 1), kind, bytes);
    }

    [Fact]
    public void Row_shows_date_without_seconds_reason_and_size()
    {
        var row = BackupPresenter.ToRow(Entry());

        Assert.Equal(("2026-11-03 14:25", "Before save from Switch", "19.2 MB"), (row.DateText, row.ReasonText, row.SizeText));
    }

    [Fact]
    public void Recovered_backup_is_explained_as_recovery_after_a_failed_save()
    {
        var row = BackupPresenter.ToRow(Entry("recovered"));

        Assert.Equal("Recovered after a failed save", row.ReasonText);
    }

    [Fact]
    public void Unknown_reason_is_shown_as_is_rather_than_hidden()
    {
        var row = BackupPresenter.ToRow(Entry("mystery"));

        Assert.Equal("mystery", row.ReasonText);
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1_500, "1.5 KB")]
    [InlineData(2_500_000, "2.5 MB")]
    public void Row_formats_the_size_in_readable_units(long bytes, string expected)
    {
        Assert.Equal(expected, BackupPresenter.ToRow(Entry(bytes: bytes)).SizeText);
    }

    [Fact]
    public void Row_keeps_the_file_name_for_identification()
    {
        Assert.Equal("pc-20261103-142501-before-switch.zip", BackupPresenter.ToRow(Entry()).FileName);
    }

    [Fact]
    public void Screen_reader_name_reads_date_reason_and_size_in_one_phrase()
    {
        var row = BackupPresenter.ToRow(Entry());

        Assert.Equal("2026-11-03 14:25, Before save from Switch, 19.2 MB", row.AutomationName);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(1)]
    [InlineData(7)]
    public void Footer_states_how_many_newest_backups_are_kept(int keep)
    {
        Assert.Equal($"Keeping the {keep} newest backups. Change this in Settings.", BackupPresenter.KeepingText(keep));
    }

    [Fact]
    public void A_backup_made_before_a_restore_says_so()
    {
        Assert.Equal("Before restoring a backup", BackupPresenter.ToRow(Entry("before-restore")).ReasonText);
    }

    [Fact]
    public void The_restore_question_names_the_backup_and_promises_a_backup_of_the_current_save()
    {
        var text = BackupPresenter.ConfirmText(BackupPresenter.ToRow(Entry()));

        Assert.Equal(
            "The PC save will be replaced with the backup from 2026-11-03 14:25 (Before save from Switch). "
            + "The current PC save is backed up first, so you can go back to it.",
            text);
    }

    [Fact]
    public void A_restore_names_the_backup_of_the_save_it_replaced()
    {
        var outcome = BackupPresenter.Outcome(
            new RestoreResult.Restored("pc-20261107-103015-before-restore.zip"), BackupPresenter.ToRow(Entry()));

        Assert.Equal(RestoreOutcomeKind.Success, outcome.Kind);
        Assert.Equal("Backup restored", outcome.Title);
        Assert.Equal(
            "The PC save is now the backup from 2026-11-03 14:25. The save it replaced is backed up as pc-20261107-103015-before-restore.zip.",
            outcome.Message);
    }

    public static TheoryData<RestoreResult, RestoreOutcomeKind, string> Refusals => new()
    {
        { new RestoreResult.Unchanged(), RestoreOutcomeKind.Informational, "The PC save already matches this backup." },
        { new RestoreResult.GameRunning(), RestoreOutcomeKind.Warning, "TotK is running. Close it, then restore the backup." },
        { new RestoreResult.Busy(), RestoreOutcomeKind.Warning, "Wait until it finishes, then restore the backup." },
        {
            new RestoreResult.NoSave(), RestoreOutcomeKind.Warning,
            "Start TotK on the PC once so it creates its save folder, then restore the backup."
        },
        {
            new RestoreResult.BadBackup("the backup is damaged: bad CRC"), RestoreOutcomeKind.Error,
            "The backup is damaged: bad CRC. The PC save was not changed."
        },
        {
            new RestoreResult.Failed("backup failed, PC save not changed: disk full"), RestoreOutcomeKind.Error,
            "Backup failed, PC save not changed: disk full."
        },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Every_other_restore_result_says_what_happened_and_what_to_do(RestoreResult result, RestoreOutcomeKind kind, string message)
    {
        var outcome = BackupPresenter.Outcome(result, BackupPresenter.ToRow(Entry()));

        Assert.Equal((kind, message), (outcome.Kind, outcome.Message));
    }
}
