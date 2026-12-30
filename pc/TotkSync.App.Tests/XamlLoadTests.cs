using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using TotkSync.App.Dialogs;
using TotkSync.App.Pages.Activity;
using TotkSync.App.Pages.Backups;
using TotkSync.App.Pages.Home;
using TotkSync.App.Pages.Settings;
using TotkSync.App.Services;
using TotkSync.Core.LauncherUpdate;
using TotkSync.Core.Pairing;
using TotkSync.Core.Recomp;
using Wpf.Ui.Controls;

namespace TotkSync.App.Tests;

public sealed class XamlLoadTests
{
    public static TheoryData<Type> Pages => new()
    {
        typeof(HomePage),
        typeof(SettingsPage),
        typeof(BackupsPage),
        typeof(ActivityPage),
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public void Page_loads_and_lays_out_with_the_app_resources(Type pageType)
    {
        WpfApp.Run(() =>
        {
            var page = (FrameworkElement)WpfApp.Services.GetRequiredService(pageType);

            page.Measure(new Size(1000, 800));
            page.Arrange(new Rect(0, 0, 1000, 800));
            page.UpdateLayout();
        });
    }

    [Fact]
    public void A_backup_row_shows_a_restore_button_wired_to_the_restore_command()
    {
        WpfApp.Run(() =>
        {
            var page = WpfApp.Services.GetRequiredService<BackupsPage>();
            var viewModel = (BackupsViewModel)page.DataContext;
            var row = new BackupRowModel("2026-11-03 14:25", "Before save from Switch", "19.2 MB",
                "pc-20261103-142501-before-switch.zip", "2026-11-03 14:25, Before save from Switch, 19.2 MB");
            viewModel.Rows.Clear();
            viewModel.Rows.Add(row);
            var window = new Window { Content = page, Width = 1200, Height = 800, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            try
            {
                window.Measure(new Size(1200, 800));
                window.Arrange(new Rect(0, 0, 1200, 800));
                window.UpdateLayout();

                var button = FindAll<Wpf.Ui.Controls.Button>(page).Single(b => Equals(b.Content, "Restore"));
                Assert.Same(viewModel.RestoreCommand, button.Command);
                var list = FindAll<System.Windows.Controls.ListView>(page).Single();
                Assert.Same(Application.Current.FindResource("GlassListView"), list.Style);
                Assert.Same(Application.Current.FindResource("GlassListViewItem"), list.ItemContainerStyle);
                Assert.True(TotkSync.App.Controls.WheelScroll.GetPassToParent(list));
                Assert.DoesNotContain(FindAll<System.Windows.Controls.ScrollViewer>(page), v => v.TemplatedParent is TotkSync.App.Controls.PageFrame);
                Assert.Same(row, button.CommandParameter);
                Assert.Equal("Restore the backup from 2026-11-03 14:25", System.Windows.Automation.AutomationProperties.GetName(button));
            }
            finally
            {
                window.Content = null;
                window.Close();
            }
        });
    }

    [Fact]
    public void The_play_card_has_the_recomp_update_button_wired_to_its_command()
    {
        WpfApp.Run(() =>
        {
            var page = WpfApp.Services.GetRequiredService<HomePage>();
            var playCard = WpfApp.Services.GetRequiredService<PlayCardViewModel>();
            var window = new Window { Content = page, Width = 1200, Height = 800, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            try
            {
                window.Measure(new Size(1200, 800));
                window.Arrange(new Rect(0, 0, 1200, 800));
                window.UpdateLayout();

                var button = FindAll<Wpf.Ui.Controls.Button>(page).Single(b => b.Name == "UpdateButton");
                Assert.Same(playCard.UpdateRecompCommand, button.Command);
                Assert.Equal("Checking for updates…", button.Content);
                Assert.False(button.IsEnabled);
            }
            finally
            {
                window.Content = null;
                window.Close();
            }
        });
    }

    [Fact]
    public void The_home_page_offers_a_launcher_update_with_a_button_wired_to_its_command()
    {
        WpfApp.Run(() =>
        {
            var page = WpfApp.Services.GetRequiredService<HomePage>();
            var update = WpfApp.Services.GetRequiredService<LauncherUpdateViewModel>();
            var before = update.Model;
            var window = new Window { Content = page, Width = 1200, Height = 800, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            try
            {
                window.Measure(new Size(1200, 800));
                window.Arrange(new Rect(0, 0, 1200, 800));
                window.UpdateLayout();
                Assert.DoesNotContain(FindAll<Wpf.Ui.Controls.Button>(page), b => b.Name == "UpdateLauncherButton" && b.ActualHeight > 0);

                update.Model = LauncherUpdatePresenter.From(
                    new LauncherUpdateStatus.Available(new LauncherRelease(new RecompVersion(1, 0, 6), 100, "")), "");
                window.UpdateLayout();

                var button = FindAll<Wpf.Ui.Controls.Button>(page).Single(b => b.Name == "UpdateLauncherButton");
                Assert.True(button.ActualHeight > 0);
                Assert.Same(update.UpdateCommand, button.Command);
            }
            finally
            {
                update.Model = before;
                window.Content = null;
                window.Close();
            }
        });
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }
            foreach (var nested in FindAll<T>(child))
            {
                yield return nested;
            }
        }
    }

    [Fact]
    public void Main_window_loads_with_the_app_resources()
    {
        WpfApp.Run(() => Assert.NotNull(WpfApp.Services.GetRequiredService<MainWindow>()));
    }

    [Fact]
    public void Firewall_help_dialog_gets_the_ContentDialog_look()
    {
        WpfApp.Run(() =>
        {
            var model = new FirewallHelpModel(FirewallCommand.Build(8765), "http://192.168.1.2:8765/status");
            var dialog = new FirewallHelpDialog(
                new ContentDialogHost(),
                model,
                WpfApp.Services.GetRequiredService<ClipboardService>(),
                WpfApp.Services.GetRequiredService<ShellOpener>(),
                WpfApp.Services.GetRequiredService<Toast>());

            AssertHasContentDialogTemplate(dialog);
        });
    }

    [Fact]
    public void Finishing_transfer_dialog_gets_the_ContentDialog_look()
    {
        WpfApp.Run(() => AssertHasContentDialogTemplate(new FinishingTransferDialog(new ContentDialogHost())));
    }

    /// <summary>
    /// WPF-UI keys its ContentDialog style by the ContentDialog type, so a subclass declared in XAML gets no
    /// style unless it names one: then it has no template, no overlay, no centering and no Close button.
    /// </summary>
    private static void AssertHasContentDialogTemplate(ContentDialog dialog)
    {
        dialog.ApplyTemplate();

        Assert.NotNull(dialog.Template);
        Assert.Same(Application.Current.FindResource(typeof(ContentDialog)), dialog.Style);
    }
}
