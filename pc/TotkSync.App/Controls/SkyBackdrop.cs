using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using TotkSync.App.Appearance;

namespace TotkSync.App.Controls;

/// <summary>
/// The sky behind every page: a gradient with the sun's glow and light beams, floating islands at three depths,
/// a shrine with a beam of light on the nearest island, drifting clouds and rising motes, and a dark veil on the
/// left so the pages stay readable. All of it is drawn here, nothing comes from the game.
/// <para>
/// The scene is rebuilt when the sky, the motion switch or the size changes. Moving parts run at 30 frames per
/// second and the static island shapes are bitmap-cached, so only their position is redrawn. With motion off the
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
    private const double IslandWidth = 320;
    private const double IslandHeight = 200;

    private const string WideRock = "M8 72 C60 52 260 52 312 72 C300 96 262 104 236 120 C214 134 204 160 182 176 C172 184 160 196 152 186 C138 168 124 150 104 134 C78 114 30 100 8 72 Z";
    private const string WideGrass = "M8 72 C60 52 260 52 312 72 C260 82 60 82 8 72 Z";
    private const string WideGrassNear = "M8 72 C60 52 260 52 312 72 C260 84 60 84 8 72 Z";
    private const string TallRock = "M40 70 C90 56 230 56 280 70 C270 100 240 120 220 150 C205 175 180 200 160 196 C140 192 120 160 100 130 C80 104 52 92 40 70 Z";
    private const string TallGrass = "M40 70 C90 56 230 56 280 70 C230 80 90 80 40 70 Z";

    private static readonly IslandSpot[] FarWide =
    [
        new(0.08, 0.20, 200, 0.55, FromRight: true),
        new(0.38, 0.09, 120, 0.40),
        new(0.34, 0.33, 150, 0.45, FromRight: true),
        new(0.04, 0.60, 170, 0.35),
        new(0.52, 0.46, 90, 0.35, FromRight: true),
    ];

    private static readonly IslandSpot[] FarTall =
    [
        new(0.22, 0.05, 110, 0.50, FromRight: true),
        new(0.58, 0.22, 90, 0.42),
        new(0.42, 0.54, 100, 0.40, FromRight: true),
        new(0.22, 0.30, 80, 0.30),
    ];

    private static readonly IslandSpot[] Middle =
    [
        new(0.44, 0.06, 240, 0.92, FromBottom: true),
        new(0.28, 0.13, 170, 0.85, FromRight: true),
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
                AddIsland(spot, index, 7, 15, FarWideShape());
            }
            foreach (var (spot, index) in FarTall.Select((spot, index) => (spot, index)))
            {
                AddIsland(spot, index + FarWide.Length, 7, 15, FarTallShape());
            }
        }

        private void AddMiddleIslands()
        {
            foreach (var (spot, index) in Middle.Select((spot, index) => (spot, index)))
            {
                AddIsland(spot, index, 14, 11, MiddleShape());
            }
        }

        private void AddIsland(IslandSpot spot, int index, double lift, double period, UIElement[] parts)
        {
            var islandHeight = spot.Width * IslandHeight / IslandWidth;
            var left = spot.FromRight ? width * (1 - spot.X) - spot.Width : width * spot.X;
            var top = spot.FromBottom ? height * (1 - spot.Y) - islandHeight : height * spot.Y;
            var island = Scaled(spot.Width / IslandWidth, cached: true, parts);
            island.Opacity = spot.Opacity;
            Add(island, left, top);
            Bob(island, lift, period, index * 3 + 1);
        }

        private UIElement[] FarWideShape() =>
        [
            Shape(WideRock, palette.RockFar),
            Shape(WideGrass, palette.GrassFar),
            Circle(96, 58, 14, palette.GrassFar),
            Circle(116, 54, 10, palette.GrassFar),
            Circle(228, 58, 12, palette.GrassFar),
            Line("M70 100 C72 120 66 134 70 150 M250 104 C248 122 254 136 250 148", palette.GrassFar, 3),
        ];

        private UIElement[] FarTallShape() =>
        [
            Shape(TallRock, palette.RockFar),
            Shape(TallGrass, palette.GrassFar),
            Shape("M146 64 Q160 40 174 64 Z", palette.ShrineStone),
            Shape("M157 64 V57 Q160 54 163 57 V64 Z", accent),
        ];

        private UIElement[] MiddleShape() =>
        [
            Shape(WideRock, palette.MidRock),
            Shape(WideGrassNear, palette.MidGrass),
            Line("M60 92 C64 116 56 132 62 156 M120 120 C118 140 124 152 120 170 M262 100 C258 118 266 130 260 146", palette.MidGrass, 3),
            Circle(80, 52, 15, palette.MidGrass),
            Circle(100, 56, 10, palette.MidGrass),
            Shape("M196 64 L200 46 L204 64 Z", palette.ShrineDark),
            Shape("M214 64 L218 50 L222 64 Z", palette.ShrineDark),
        ];

        private void AddClouds()
        {
            for (var i = 0; i < 6; i++)
            {
                var cloudWidth = 260 + Math.Round(Rand(i, 1) * 320);
                var cloudHeight = Math.Round(cloudWidth * (0.22 + Rand(i, 2) * 0.12));
                var fill = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.6), Center = new Point(0.5, 0.6) };
                fill.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(palette.Cloud, 0.95), 0));
                fill.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(palette.Cloud, 0.45), 0.4));
                fill.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(palette.Cloud, 0), 1));
                var drift = new TranslateTransform();
                var cloud = new Ellipse
                {
                    Width = cloudWidth,
                    Height = cloudHeight,
                    Fill = Frozen(fill),
                    Opacity = 0.18 + Rand(i, 5) * 0.28,
                    RenderTransform = drift,
                    CacheMode = new BitmapCache(),
                };
                Add(cloud, 0, height * (0.06 + Rand(i, 3) * 0.62));
                var seconds = 70 + Math.Round(Rand(i, 4) * 70);
                if (animated)
                {
                    Run(drift, TranslateTransform.XProperty,
                        new DoubleAnimation(-cloudWidth, width, TimeSpan.FromSeconds(seconds)), Rand(i, 6) * seconds);
                }
                else
                {
                    drift.X = Rand(i, 6) * width - cloudWidth / 2;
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
            const double islandWidth = 460;
            const double scale = islandWidth / IslandWidth;
            var island = new Canvas { Width = islandWidth, Height = IslandHeight * scale };
            island.Children.Add(Scaled(scale, cached: false, NearBackLayer()));
            island.Children.Add(Scaled(scale, cached: true, NearIslandShape()));
            island.Children.Add(Scaled(scale, cached: false, NearFrontLayer()));
            Add(island, width + 40 - islandWidth, height - 40 - IslandHeight * scale);
            Bob(island, 14, 11, 0);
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
            SetPosition(wideBeam, 149, -292);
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
            SetPosition(coreBeam, 165, -292);
            Pulse(coreBeam, 0.55, 1, 4, 0);

            return [wideBeam, coreBeam];
        }

        private Rectangle Waterfall()
        {
            var water = Color.FromRgb(220, 245, 255);
            var stripes = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 21),
                SpreadMethod = GradientSpreadMethod.Repeat,
            };
            stripes.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(water, 0.8), 0));
            stripes.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(water, 0.8), 0.45));
            stripes.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(water, 0.45), 0.55));
            stripes.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(water, 0.45), 1));
            var flow = new TranslateTransform();
            stripes.Transform = flow;
            var waterfall = new Rectangle
            {
                Width = 8,
                Height = 220,
                RadiusX = 4,
                RadiusY = 4,
                Fill = stripes,
                Opacity = 0.55,
                OpacityMask = Frozen(Down(Colors.Black, Colors.Black, Colors.Transparent)),
            };
            SetPosition(waterfall, 36, 72);
            Run(flow, TranslateTransform.YProperty, new DoubleAnimation(0, 21, TimeSpan.FromSeconds(1.2)), 0);
            return waterfall;
        }

        private UIElement[] NearIslandShape() =>
        [
            Shape(WideRock, palette.RockNear),
            Line("M40 96 C90 110 120 126 140 150 M200 104 C214 120 220 136 206 160", palette.RockLine, 3),
            Shape(WideGrassNear, palette.GrassNear),
            Box(88, 34, 5, 26, palette.RockNear),
            Circle(90, 34, 18, palette.GrassNear),
            Box(246, 42, 4, 20, palette.RockNear),
            Circle(248, 42, 13, palette.GrassNear),
            Circle(262, 50, 9, palette.GrassNear),
            Shape("M120 66 L124 48 L128 66 Z", palette.ShrineDark),
            Shape("M212 66 L216 48 L220 66 Z", palette.ShrineDark),
            Box(132, 60, 76, 7, palette.ShrineDark),
            Box(140, 54, 60, 7, palette.ShrineStone),
            Box(148, 30, 44, 25, palette.ShrineStone),
            Shape("M144 30 Q170 -2 196 30 Z", palette.ShrineDark),
            Box(144, 28, 52, 4, palette.ShrineStone),
            Box(148, 32, 5, 22, palette.ShrineDark),
            Box(187, 32, 5, 22, palette.ShrineDark),
            Line("M156 22 H184", SkyPalette.WithAlpha(accent, 0.7), 1.5),
        ];

        private UIElement[] NearFrontLayer()
        {
            var glowFill = new RadialGradientBrush();
            glowFill.GradientStops.Add(new GradientStop(_accentGlow, 0));
            glowFill.GradientStops.Add(new GradientStop(SkyPalette.WithAlpha(accent, 0), 0.7));
            var glow = new Ellipse { Width = 62, Height = 62, Fill = Frozen(glowFill) };
            SetPosition(glow, 139, 11);
            var door = Shape("M162 54 V42 Q170 33 178 42 V54 Z", accent);
            var orb = Circle(170, 10, 3.2, _accentLight);
            foreach (var part in new UIElement[] { glow, door, orb })
            {
                Pulse(part, 0.55, 1, 3, 0);
            }
            return [glow, door, orb, Waterfall()];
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

        /// <summary>
        /// Parts drawn in the 320 x 200 island space, scaled to size. A cached holder keeps its bitmap at the
        /// final scale, so bobbing moves the bitmap instead of redrawing the shapes.
        /// </summary>
        private static Canvas Scaled(double scale, bool cached, UIElement[] parts)
        {
            var art = new Canvas { Width = IslandWidth, Height = IslandHeight, RenderTransform = new ScaleTransform(scale, scale) };
            foreach (var part in parts)
            {
                art.Children.Add(part);
            }
            var holder = new Canvas { Width = IslandWidth * scale, Height = IslandHeight * scale };
            if (cached)
            {
                holder.CacheMode = new BitmapCache();
            }
            holder.Children.Add(art);
            return holder;
        }

        private static Path Shape(string data, Color fill) =>
            new() { Data = Geometry.Parse(data), Fill = Frozen(new SolidColorBrush(fill)) };

        private static Path Line(string data, Color stroke, double thickness) =>
            new() { Data = Geometry.Parse(data), Stroke = Frozen(new SolidColorBrush(stroke)), StrokeThickness = thickness };

        private static Rectangle Box(double x, double y, double boxWidth, double boxHeight, Color fill)
        {
            var box = new Rectangle { Width = boxWidth, Height = boxHeight, Fill = Frozen(new SolidColorBrush(fill)) };
            SetPosition(box, x, y);
            return box;
        }

        private static Ellipse Circle(double centerX, double centerY, double radius, Color fill)
        {
            var circle = new Ellipse { Width = radius * 2, Height = radius * 2, Fill = Frozen(new SolidColorBrush(fill)) };
            SetPosition(circle, centerX - radius, centerY - radius);
            return circle;
        }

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
