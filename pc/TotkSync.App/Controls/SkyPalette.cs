using System.Windows.Media;
using TotkSync.App.Appearance;

namespace TotkSync.App.Controls;

/// <summary>The colours of one sky: the gradient, the sun's glow, the islands near and far, clouds and motes.</summary>
internal sealed record SkyPalette(
    (Color Color, double Offset)[] Sky,
    Color SunInner,
    Color SunMiddle,
    Color RockFar,
    Color GrassFar,
    Color RockNear,
    Color RockLine,
    Color GrassNear,
    Color ShrineStone,
    Color ShrineDark,
    Color MidRock,
    Color MidGrass,
    Color Cloud,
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
        RockFar: Hex("#6C86A3"),
        GrassFar: Hex("#86A7A0"),
        RockNear: Hex("#3C4A63"),
        RockLine: Hex("#4D5D78"),
        GrassNear: Hex("#4F7F66"),
        ShrineStone: Hex("#C4CCD6"),
        ShrineDark: Hex("#8B98AA"),
        MidRock: Hex("#53637D"),
        MidGrass: Hex("#6A9580"),
        Cloud: Hex("#FFFFFF"),
        Mote: Hex("#FFFAE1"),
        Stars: 0);

    private static readonly SkyPalette Sunset = new(
        [(Hex("#16203F"), 0), (Hex("#33386A"), 0.34), (Hex("#8E5577"), 0.64), (Hex("#E39A6A"), 0.88), (Hex("#F4C08A"), 1)],
        SunInner: Color.FromArgb(140, 255, 196, 140),
        SunMiddle: Color.FromArgb(46, 255, 160, 120),
        RockFar: Hex("#4A3D63"),
        GrassFar: Hex("#5D5A7C"),
        RockNear: Hex("#2A2341"),
        RockLine: Hex("#3A3158"),
        GrassNear: Hex("#3D5A52"),
        ShrineStone: Hex("#8A7F9E"),
        ShrineDark: Hex("#5B5276"),
        MidRock: Hex("#3A3052"),
        MidGrass: Hex("#4B6A63"),
        Cloud: Hex("#FFD6C8"),
        Mote: Hex("#FFE2AA"),
        Stars: 0);

    private static readonly SkyPalette Night = new(
        [(Hex("#050A1A"), 0), (Hex("#0B1631"), 0.45), (Hex("#16264D"), 0.8), (Hex("#24386A"), 1)],
        SunInner: Color.FromArgb(77, 150, 190, 255),
        SunMiddle: Color.FromArgb(20, 120, 160, 255),
        RockFar: Hex("#1D2747"),
        GrassFar: Hex("#24345A"),
        RockNear: Hex("#0F1630"),
        RockLine: Hex("#1C2647"),
        GrassNear: Hex("#173A40"),
        ShrineStone: Hex("#3C4C74"),
        ShrineDark: Hex("#27345C"),
        MidRock: Hex("#151D3A"),
        MidGrass: Hex("#1D4148"),
        Cloud: Hex("#AABEEB"),
        Mote: Hex("#A0F0DC"),
        Stars: 60);

    public static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static Color WithAlpha(Color color, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);
}
