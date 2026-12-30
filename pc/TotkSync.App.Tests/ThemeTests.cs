using System.Windows;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using TotkSync.App.Appearance;
using TotkSync.App.Controls;
using TotkSync.App.Pages.Settings;

namespace TotkSync.App.Tests;

public sealed class ThemeTests
{
    [Theory]
    [InlineData(SkyTheme.Day)]
    [InlineData(SkyTheme.Sunset)]
    [InlineData(SkyTheme.Night)]
    public void The_sky_draws_every_theme_and_moves_only_when_asked(SkyTheme theme)
    {
        WpfApp.Run(() =>
        {
            var sky = Sized(new SkyBackdrop { Theme = theme, IsAnimated = true });
            sky.Rebuild();
            Assert.True(sky.Children.Count > 40);
            Assert.True(sky.RunningAnimations > 30);

            sky.IsAnimated = false;

            Assert.True(sky.Children.Count > 40);
            Assert.Equal(0, sky.RunningAnimations);
        });
    }

    [Fact]
    public void The_night_sky_has_stars_the_day_sky_has_none()
    {
        WpfApp.Run(() =>
        {
            var night = Sized(new SkyBackdrop { Theme = SkyTheme.Night });
            var day = Sized(new SkyBackdrop { Theme = SkyTheme.Day });
            night.Rebuild();
            day.Rebuild();

            Assert.Equal(60, night.Children.Count - day.Children.Count);
        });
    }

    [Fact]
    public void An_unsized_sky_draws_nothing()
    {
        WpfApp.Run(() =>
        {
            var sky = new SkyBackdrop { IsAnimated = true };
            sky.Rebuild();

            Assert.Empty(sky.Children);
            Assert.Equal(0, sky.RunningAnimations);
        });
    }

    [Fact]
    public void The_display_font_is_the_bundled_Cinzel()
    {
        WpfApp.Run(() =>
        {
            var family = (FontFamily)Application.Current.FindResource("DisplayFont");
            var typeface = family.GetTypefaces().First();

            Assert.True(typeface.TryGetGlyphTypeface(out var glyphs));
            Assert.Contains("Cinzel", glyphs.FamilyNames.Values);
        });
    }

    [Fact]
    public void Cards_are_dark_glass_so_the_sky_shows_through()
    {
        WpfApp.Run(() =>
        {
            var card = (SolidColorBrush)Application.Current.FindResource("CardBackground");

            Assert.InRange(card.Color.A, 150, 230);
            Assert.True(card.Color.R < 40 && card.Color.G < 40 && card.Color.B < 50);
        });
    }

    [Fact]
    public void The_settings_page_offers_the_sky_choices()
    {
        WpfApp.Run(() =>
        {
            var viewModel = WpfApp.Services.GetRequiredService<SettingsViewModel>();

            Assert.Equal(SkyChoice.Auto, viewModel.SelectedSky.Value);
            Assert.Equal(SystemParameters.ClientAreaAnimation, viewModel.AnimateBackground);
            Assert.Equal(4, viewModel.SkyOptions.Count);
        });
    }

    private static SkyBackdrop Sized(SkyBackdrop sky)
    {
        sky.Measure(new Size(1100, 720));
        sky.Arrange(new Rect(0, 0, 1100, 720));
        return sky;
    }
}
