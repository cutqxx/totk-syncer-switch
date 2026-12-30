using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using TotkSync.App.Appearance;

namespace TotkSync.App.Controls;

/// <summary>
/// The sky behind every page: a gradient with the sun's glow and light beams, floating islands at three depths,
/// a shrine with a beam of light on the nearest island, drifting clouds and rising motes, and a dark veil on the
/// left so the pages stay readable. The paintings are embedded PNG layers.
/// <para>
/// The scene is rebuilt when the sky, the motion switch or the size changes. Moving parts run at 30 frames per
/// second and the paintings are decoded once, so only their position is redrawn. With motion off the
/// scene is drawn once with no clocks at all.
/// </para>
/// </summary>
public sealed class SkyBackdrop : Canvas
{
    public static readonly DependencyProperty ThemeProperty = DependencyProperty.Register(
        nameof(Theme), typeof(SkyTheme), typeof(SkyBackdrop), new PropertyMetadata(SkyTheme.Night, OnSceneChanged));

    public static readonly DependencyProperty IsAnimatedProperty = DependencyProperty.Register(
        nameof(IsAnimated), typeof(bool), typeof(SkyBackdrop), new PropertyMetadata(false, OnSceneChanged));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Color), typeof(SkyBackdrop), new PropertyMetadata(SkyPalette.Hex("#5EE6C1"), OnSceneChanged));

    private const int FrameRate = 30;
    private static class Art
    {
        private static readonly BitmapSource Islands = Load("Islands", 1086);
        public static readonly BitmapSource Bridge = Crop(0, 530);
        public static readonly BitmapSource Tower = Crop(750, 200);
        public static readonly BitmapSource Shrine = Load("Shrine", 1152);
        public static readonly BitmapSource Cloud = Load("Cloud", 1086);

        private static BitmapSource Load(string name, int pixels)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri($"pack://application:,,,/TotkSync;component/Resources/Sky/{name}.png");
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = pixels;
            image.EndInit();
            image.Freeze();
            return image;
        }

        private static BitmapSource Crop(int x, int pixels)
        {
            var image = new CroppedBitmap(Islands, new Int32Rect(x, 0, pixels, Islands.PixelHeight));
            image.Freeze();
            return image;
        }
    }

    private static readonly IslandSpot[] FarWide =
    [
        new(0.04, 0.14, 132, 0.38, FromRight: true),
        new(0.30, 0.09, 86, 0.26),
        new(0.37, 0.42, 105, 0.27),
        new(0.04, 0.60, 170, 0.35),
        new(0.54, 0.65, 60, 0.22),
    ];

    private static readonly IslandSpot[] FarTall =
    [
        new(0.73, 0.10, 39, 0.46),
        new(0.48, 0.19, 32, 0.35),
        new(0.30, 0.63, 45, 0.40),
        new(0.22, 0.30, 52, 0.30),
    ];

    private static readonly IslandSpot[] Middle =
    [
        new(0.38, 0.04, 188, 0.73, FromBottom: true),
        new(0.53, 0.24, 143, 0.68),
    ];

    private readonly List<AnimationClock> _clocks = [];
    private readonly DispatcherTimer _resizeDelay;

    public SkyBackdrop()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        Focusable = false;
        _resizeDelay = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _resizeDelay.Tick += (_, _) =>
        {
            _resizeDelay.Stop();
            Rebuild();
        };
        SizeChanged += (_, _) =>
        {
            _resizeDelay.Stop();
            _resizeDelay.Start();
        };
        Loaded += (_, _) => Rebuild();
        Unloaded += (_, _) => StopClocks();
    }

    public SkyTheme Theme
    {
        get => (SkyTheme)GetValue(ThemeProperty);
        set => SetValue(ThemeProperty, value);
    }

    public bool IsAnimated
    {
        get => (bool)GetValue(IsAnimatedProperty);
        set => SetValue(IsAnimatedProperty, value);
    }

    public Color Accent
    {
        get => (Color)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    /// <summary>How many animation clocks the current scene runs; zero when it holds still.</summary>
    public int RunningAnimations => _clocks.Count;

    public void Rebuild()
    {
        StopClocks();
        Children.Clear();
        if (ActualWidth < 1 || ActualHeight < 1)
        {
            return;
        }
        new Scene(this, SkyPalette.For(Theme), Accent, IsAnimated, ActualWidth, ActualHeight).Build();
    }

    private static void OnSceneChanged(DependencyObject owner, DependencyPropertyChangedEventArgs e) => ((SkyBackdrop)owner).Rebuild();

    private void StopClocks()
    {
        foreach (var clock in _clocks)
        {
            clock.Controller?.Remove();
        }
        _clocks.Clear();
    }

    /// <summary>Where an island sits: fractions of the window from the left (or right) and top (or bottom).</summary>
    private sealed record IslandSpot(double X, double Y, double Width, double Opacity, bool FromRight = false, bool FromBottom = false);

    private sealed class Scene(SkyBackdrop owner, SkyPalette palette, Color accent, bool animated, double width, double height)
    {
        private readonly Color _accentLight = Color.FromRgb(
            (byte)Math.Min(255, accent.R + 60), (byte)Math.Min(255, accent.G + 40), (byte)Math.Min(255, accent.B + 40));

        private readonly Color _accentGlow = SkyPalette.WithAlpha(accent, 0.45);

        public void Build()
        {
            AddSky();
            AddSunAndBeams();
            AddStars();
            AddFarIslands();
            AddClouds();
            AddMiddleIslands();
            AddDebris();
            AddNearIsland();
            AddMotes();
            AddVeil();
        }

        private void AddSky()
        {
            var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            foreach (var (color, offset) in palette.Sky)
            {
                sky.GradientStops.Add(new GradientStop(color, offset));
            }
            Add(new Rectangle { Width = width, Height = height, Fill = Frozen(sky) }, 0, 0);
        }

        private void AddSunAndBeams()
        {
            var sun = new RadialGradientBrush();
            sun.GradientStops.Add(new GradientStop(palette.SunInner, 0));
            sun.GradientStops.Add(new GradientStop(palette.SunMiddle, 0.4));
            sun.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(palette.SunMiddle, 0), 0.7));
            Add(new Ellipse { Width = 620, Height = 620, Fill = Frozen(sun) }, width * 0.62 - 310, height * 0.46 - 310);

            AddBeam(width * 0.48, 180, 0);
            AddBeam(width * 0.70, 110, 4);
        }

        private void AddBeam(double left, double beamWidth, double offsetSeconds)
        {
            var warm = Color.FromRgb(255, 240, 210);
            var beam = new Rectangle
            {
                Width = beamWidth,
                Height = height * 1.2,
                Fill = Frozen(Across(SkyPalette.WithAlpha(warm, 0), SkyPalette.WithAlpha(warm, 0.5))),
                OpacityMask = Frozen(Down(Colors.Transparent, Colors.Black, Colors.Transparent)),
                Opacity = 0.18,
                RenderTransform = new RotateTransform(18, beamWidth / 2, height * 0.6),
            };
            Add(beam, left, -height * 0.1);
            Pulse(beam, 0.10, 0.26, 9, offsetSeconds);
        }

        private void AddStars()
        {
            for (var i = 0; i < palette.Stars; i++)
            {
                var size = Rand(i, 11) > 0.85 ? 2 : 1;
                var star = new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = 0.35 + Rand(i, 14) * 0.6 };
                Add(star, Rand(i, 12) * width, Rand(i, 13) * height * 0.6);
            }
        }

        private void AddFarIslands()
        {
            foreach (var (spot, index) in FarWide.Select((spot, index) => (spot, index)))
            {
                AddIsland(spot, index, 7, 15, Art.Bridge);
            }
            foreach (var (spot, index) in FarTall.Select((spot, index) => (spot, index)))
            {
                AddIsland(spot, index + FarWide.Length, 7, 15, Art.Tower);
            }
        }

        private void AddMiddleIslands()
        {
            foreach (var (spot, index) in Middle.Select((spot, index) => (spot, index)))
            {
                AddIsland(spot, index, 14, 11, Art.Bridge);
            }
        }

        private void AddIsland(IslandSpot spot, int index, double lift, double period, BitmapSource source)
        {
            var size = spot.Width * Math.Min(width / 1100, height / 720);
            var island = Landscape(source, size);
            island.Opacity = spot.Opacity;
            var left = spot.FromRight ? width * (1 - spot.X) - size : width * spot.X;
            var top = spot.FromBottom ? height * (1 - spot.Y) - island.Height : height * spot.Y;
            Add(island, left, top);
            Bob(island, lift, period + index * 0.7, index * 3 + 1);
        }

        private Grid Landscape(BitmapSource source, double size)
        {
            var layer = new Grid { Width = size, Height = size * source.PixelHeight / source.PixelWidth };
            layer.Children.Add(new Image { Source = source, Stretch = Stretch.Fill });
            if (owner.Theme != SkyTheme.Day)
            {
                var tint = owner.Theme == SkyTheme.Night
                    ? Color.FromArgb(176, 10, 24, 66)
                    : Color.FromArgb(62, 106, 42, 85);
                layer.Children.Add(new Rectangle
                {
                    Fill = Frozen(new SolidColorBrush(tint)),
                    OpacityMask = Frozen(new ImageBrush(source)),
                });
            }
            return layer;
        }

        private void AddClouds()
        {
            for (var i = 0; i < 6; i++)
            {
                var cloudWidth = width * (0.32 + Rand(i, 1) * 0.38);
                var drift = new TranslateTransform();
                var cloud = new Image
                {
                    Source = Art.Cloud,
                    Width = cloudWidth,
                    Height = cloudWidth * (0.21 + Rand(i, 2) * 0.12),
                    Stretch = Stretch.Fill,
                    Opacity = (owner.Theme == SkyTheme.Night ? 0.14 : 0.48) * (0.6 + Rand(i, 5) * 0.4),
                    RenderTransform = drift,
                };
                Add(cloud, 0, height * (0.04 + i * 0.15));
                var seconds = 70 + Math.Round(Rand(i, 4) * 70);
                if (animated)
                {
                    Run(drift, TranslateTransform.XProperty,
                        new DoubleAnimation(-cloudWidth, width, TimeSpan.FromSeconds(seconds)), Rand(i, 6) * seconds);
                }
                else
                {
                    drift.X = Rand(i, 6) * (width + cloudWidth) - cloudWidth;
                }
            }
        }

        private void AddDebris()
        {
            (double Right, double Bottom, double Width)[] rocks =
            [
                (420, 210, 26), (470, 150, 16), (60, 360, 22), (380, 300, 12), (150, 30, 18),
                (width * 0.30 + 14, height * 0.70 - 10, 14), (width * 0.48 - 20, height * 0.26, 20),
            ];
            foreach (var ((right, bottom, rockWidth), index) in rocks.Select((rock, index) => (rock, index)))
            {
                var scale = rockWidth / 22;
                var rock = new Canvas { Width = 22, Height = 16, RenderTransform = new ScaleTransform(scale, scale) };
                rock.Children.Add(Shape("M2 6 L10 1 L20 4 L17 12 L8 14 Z", palette.RockNear));
                rock.Children.Add(Shape("M2 6 L10 1 L20 4 L10 6 Z", palette.GrassNear));
                var holder = new Canvas { CacheMode = new BitmapCache() };
                holder.Children.Add(rock);
                Add(holder, width - right - rockWidth, height - bottom - rockWidth * 16 / 22);
                Bob(holder, 14, 6 + index % 3 * 2, index * 1.3);
            }
        }

        private void AddNearIsland()
        {
            // Coordinates follow the 1536 x 1024 painting at 1:4 scale.
            var scale = Math.Min(width * 0.44 / 384, height * 0.49 / 256);
            var island = new Canvas { Width = 384, Height = 256, RenderTransform = new ScaleTransform(scale, scale) };
            foreach (var beam in NearBackLayer())
            {
                island.Children.Add(beam);
            }
            island.Children.Add(Landscape(Art.Shrine, 384));
            var glow = new Ellipse
            {
                Width = 72, Height = 82,
                Fill = Frozen(new RadialGradientBrush(_accentGlow, SkyPalette.WithAlpha(accent, 0))),
            };
            SetPosition(glow, 196, 35);
            island.Children.Add(glow);
            Pulse(glow, 0.28, 1, 4, 0);
            island.Children.Add(Waterfall());
            var holder = new Canvas();
            holder.Children.Add(island);
            Add(holder, width * 0.99 - 384 * scale, height * 0.96 - 256 * scale);
            Bob(holder, 12, 13, 0);
        }

        private UIElement[] NearBackLayer()
        {
            var wideBeam = new Rectangle
            {
                Width = 42,
                Height = 302,
                Fill = Frozen(Across(SkyPalette.WithAlpha(accent, 0), _accentGlow)),
                OpacityMask = Frozen(Down(Colors.Transparent, Colors.Black)),
                Opacity = 0.7,
            };
            SetPosition(wideBeam, 211, -292);
            Pulse(wideBeam, 0.55 * 0.7, 0.7, 4, 0);

            var coreBeam = new Rectangle
            {
                Width = 10,
                Height = 302,
                RadiusX = 5,
                RadiusY = 5,
                Fill = Frozen(Across(SkyPalette.WithAlpha(_accentLight, 0), _accentLight)),
                OpacityMask = Frozen(Down(Colors.Transparent, Colors.Black)),
            };
            SetPosition(coreBeam, 227, -292);
            Pulse(coreBeam, 0.55, 1, 4, 0);

            return [wideBeam, coreBeam];
        }

        private Canvas Waterfall()
        {
            var water = Color.FromRgb(200, 249, 255);
            var fall = new Canvas
            {
                Width = 9,
                Height = 128,
                Background = Frozen(Across(Colors.Transparent, SkyPalette.WithAlpha(water, 0.45))),
                OpacityMask = Frozen(Down(Colors.Transparent, Colors.Black, Colors.Black, Colors.Transparent)),
            };
            SetPosition(fall, 30.5, 155);
            for (var i = 0; i < 4; i++)
            {
                var length = 31 + i * 7;
                var flow = new TranslateTransform();
                var stream = Down(Colors.Transparent, SkyPalette.WithAlpha(water, 0.65), Colors.Transparent);
                stream.MappingMode = BrushMappingMode.Absolute;
                stream.EndPoint = new Point(0, length);
                stream.SpreadMethod = GradientSpreadMethod.Repeat;
                stream.Transform = flow;
                var strand = new Rectangle { Width = 1.3, Height = fall.Height, Fill = stream };
                SetPosition(strand, 1 + i * 2, 0);
                fall.Children.Add(strand);
                Run(flow, TranslateTransform.YProperty,
                    new DoubleAnimation(0, length, TimeSpan.FromSeconds(0.72 + i * 0.08)), i * 0.23);
            }
            return fall;
        }

        private void AddMotes()
        {
            for (var i = 0; i < 22; i++)
            {
                var size = 2 + Math.Round(Rand(i, 7) * 4);
                var glowSize = size * 3;
                var fill = new RadialGradientBrush();
                fill.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(palette.Mote, 0.95), 0));
                fill.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(palette.Mote, 0.5), 0.3));
                fill.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(palette.Mote, 0), 1));
                var rise = new TranslateTransform();
                var mote = new Ellipse { Width = glowSize, Height = glowSize, Fill = Frozen(fill), RenderTransform = rise };
                Add(mote, Rand(i, 8) * width, height + 10);
                var seconds = 9 + Math.Round(Rand(i, 9) * 12);
                if (animated)
                {
                    var offset = Rand(i, 10) * seconds;
                    Run(rise, TranslateTransform.YProperty, new DoubleAnimation(0, -620, TimeSpan.FromSeconds(seconds)), offset);
                    var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds) };
                    fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                    fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromPercent(0.12)));
                    fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                    Run(mote, UIElement.OpacityProperty, fade, offset);
                }
                else
                {
                    rise.Y = -Rand(i, 10) * 600;
                    mote.Opacity = 0.6;
                }
            }
        }

        private void AddVeil()
        {
            var veil = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            var ink = Color.FromRgb(6, 12, 22);
            veil.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(ink, 0.72), 0));
            veil.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(ink, 0.42), 0.46));
            veil.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(ink, 0), 0.78));
            Add(new Rectangle { Width = width, Height = height, Fill = Frozen(veil) }, 0, 0);
        }

        private void Bob(UIElement element, double lift, double periodSeconds, double offsetSeconds)
        {
            var bob = new TranslateTransform();
            element.RenderTransform = bob;
            var half = TimeSpan.FromSeconds(periodSeconds / 2);
            var animation = new DoubleAnimation(0, -lift, half)
            {
                AutoReverse = true,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Run(bob, TranslateTransform.YProperty, animation, offsetSeconds % periodSeconds);
        }

        private void Pulse(UIElement element, double from, double to, double periodSeconds, double offsetSeconds)
        {
            var animation = new DoubleAnimation(from, to, TimeSpan.FromSeconds(periodSeconds / 2))
            {
                AutoReverse = true,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Run(element, UIElement.OpacityProperty, animation, offsetSeconds % periodSeconds);
        }

        private void Run(IAnimatable target, DependencyProperty property, AnimationTimeline animation, double offsetSeconds)
        {
            if (!animated)
            {
                return;
            }
            Timeline.SetDesiredFrameRate(animation, FrameRate);
            animation.RepeatBehavior = RepeatBehavior.Forever;
            animation.Freeze();
            var clock = animation.CreateClock();
            target.ApplyAnimationClock(property, clock);
            if (offsetSeconds > 0)
            {
                clock.Controller?.Seek(TimeSpan.FromSeconds(offsetSeconds), TimeSeekOrigin.BeginTime);
            }
            owner._clocks.Add(clock);
        }

        private void Add(UIElement element, double left, double top)
        {
            SetPosition(element, left, top);
            owner.Children.Add(element);
        }

        private static Path Shape(string data, Color fill) =>
            new() { Data = Geometry.Parse(data), Fill = Frozen(new SolidColorBrush(fill)) };

        /// <summary>A horizontal band: clear at both edges, <paramref name="middle"/> in the centre.</summary>
        private static LinearGradientBrush Across(Color edge, Color middle)
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            brush.GradientStops.Add(new GradientStop(edge, 0));
            brush.GradientStops.Add(new GradientStop(middle, 0.5));
            brush.GradientStops.Add(new GradientStop(edge, 1));
            return brush;
        }

        private static LinearGradientBrush Down(params Color[] colors)
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            for (var i = 0; i < colors.Length; i++)
            {
                brush.GradientStops.Add(new GradientStop(colors[i], colors.Length == 1 ? 0 : (double)i / (colors.Length - 1)));
            }
            return brush;
        }

        private static T Frozen<T>(T freezable)
            where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }

        private static void SetPosition(UIElement element, double left, double top)
        {
            SetLeft(element, left);
            SetTop(element, top);
        }

        /// <summary>The same scatter on every run, so the sky looks the same each time the window opens.</summary>
        private static double Rand(int index, int salt)
        {
            var x = Math.Sin(index * 12.9898 + salt * 78.233) * 43758.5453;
            return x - Math.Floor(x);
        }
    }
}
