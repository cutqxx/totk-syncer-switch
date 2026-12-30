using System.Reflection;
using TotkSync.Core.Recomp;

namespace TotkSync.App.Services;

public static class AppVersion
{
    /// <summary>"1.0.42+commit" for a release, "0.0.0-dev+commit" for a local build.</summary>
    public static string? Informational { get; } =
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

    /// <summary>A local build is 0.0.0, older than every release.</summary>
    public static RecompVersion Number { get; } = RecompVersion.TryParse(Informational) ?? default;
}
