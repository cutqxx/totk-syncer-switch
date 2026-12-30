using System.Windows.Media;
using TotkSync.App.Appearance;

namespace TotkSync.App.Controls;

/// <summary>The colours of one sky: the gradient, the sun's glow, the rocks and motes.</summary>
internal sealed record SkyPalette(
    (Color Color, double Offset)[] Sky,
    Color SunInner,
    Color SunMiddle,
    Color RockNear,
    Color GrassNear,
    Color Mote,
    int Stars)
{
    public static SkyPalette For(SkyTheme theme) => theme switch
    {
        SkyTheme.Day => Day,
        SkyTheme.Sunset => Sunset,
        _ => Night,
    };

    private static readonly SkyPalette Day = new(
        [(Hex("#2B5D8F"), 0), (Hex("#5F97C4"), 0.36), (Hex("#A9C7DD"), 0.62), (Hex("#F2CDA5"), 0.88), (Hex("#FBE4C4"), 1)],
        SunInner: Color.FromArgb(191, 255, 240, 205),
        SunMiddle: Color.FromArgb(64, 255, 226, 180),
        RockNear: Hex("#3C4A63"),
        GrassNear: Hex("#4F7F66"),
        Mote: Hex("#FFFAE1"),
        Stars: 0);

    private static readonly SkyPalette Sunset = new(
        [(Hex("#16203F"), 0), (Hex("#33386A"), 0.34), (Hex("#8E5577"), 0.64), (Hex("#E39A6A"), 0.88), (Hex("#F4C08A"), 1)],
        SunInner: Color.FromArgb(140, 255, 196, 140),
        SunMiddle: Color.FromArgb(46, 255, 160, 120),
        RockNear: Hex("#2A2341"),
        GrassNear: Hex("#3D5A52"),
        Mote: Hex("#FFE2AA"),
        Stars: 0);

    private static readonly SkyPalette Night = new(
        [(Hex("#050A1A"), 0), (Hex("#0B1631"), 0.45), (Hex("#16264D"), 0.8), (Hex("#24386A"), 1)],
        SunInner: Color.FromArgb(77, 150, 190, 255),
        SunMiddle: Color.FromArgb(20, 120, 160, 255),
        RockNear: Hex("#0F1630"),
        GrassNear: Hex("#173A40"),
        Mote: Hex("#A0F0DC"),
        Stars: 60);

    public static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static Color WithAlpha(Color color, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);
}
