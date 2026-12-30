using System.Globalization;

namespace TotkSync.Core.Recomp;

/// <summary>
/// A totk-pc-recomp version: "X.Y.Z", compared number by number (0.4.10 is newer than 0.4.9). A leading "v" (release
/// tags) and anything from "+" or "-" on (build suffix in totk-install.json, "0.4.1+6151ac4f") are ignored.
/// </summary>
public readonly record struct RecompVersion(int Major, int Minor, int Patch) : IComparable<RecompVersion>
{
    public static RecompVersion? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        var core = text.Trim();
        if (core.StartsWith('v') || core.StartsWith('V'))
        {
            core = core[1..];
        }
        var end = core.IndexOfAny(['+', '-']);
        if (end >= 0)
        {
            core = core[..end];
        }
        var parts = core.Split('.');
        if (parts.Length != 3 || !parts.All(IsNumber))
        {
            return null;
        }
        return new RecompVersion(Parse(parts[0]), Parse(parts[1]), Parse(parts[2]));
    }

    public int CompareTo(RecompVersion other)
    {
        var major = Major.CompareTo(other.Major);
        if (major != 0)
        {
            return major;
        }
        var minor = Minor.CompareTo(other.Minor);
        return minor != 0 ? minor : Patch.CompareTo(other.Patch);
    }

    public static bool operator >(RecompVersion left, RecompVersion right) => left.CompareTo(right) > 0;

    public static bool operator <(RecompVersion left, RecompVersion right) => left.CompareTo(right) < 0;

    public static bool operator >=(RecompVersion left, RecompVersion right) => left.CompareTo(right) >= 0;

    public static bool operator <=(RecompVersion left, RecompVersion right) => left.CompareTo(right) <= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";

    private static bool IsNumber(string part) => part.Length is > 0 and <= 9 && part.All(char.IsAsciiDigit);

    private static int Parse(string part) => int.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture);
}
