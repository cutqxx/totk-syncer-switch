using System.Globalization;
using TotkSync.Core.Recomp;

namespace TotkSync.Core.LauncherUpdate;

/// <param name="Target">The launcher to replace.</param>
/// <param name="NewExe">The downloaded launcher, which is also the running helper.</param>
public sealed record SwapRequest(int OldProcessId, string Target, string NewExe, RecompVersion Version);

/// <summary>The command lines the launcher uses to talk to its own copies during an update.</summary>
public static class LauncherArguments
{
    private const string SwapFlag = "--finish-update";
    private const string UpdatedFlag = "--updated";

    public static string[] Swap(int oldProcessId, string target, RecompVersion version) =>
        [SwapFlag, oldProcessId.ToString(CultureInfo.InvariantCulture), target, version.ToString()];

    public static SwapRequest? ParseSwap(IReadOnlyList<string> args, string? runningExe)
    {
        return args.Count == 4 && args[0] == SwapFlag && runningExe is not null
               && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var processId)
               && Path.IsPathFullyQualified(args[2])
               && RecompVersion.TryParse(args[3]) is { } version
            ? new SwapRequest(processId, args[2], runningExe, version)
            : null;
    }

    public static string[] Updated() => [UpdatedFlag];

    /// <summary>True for the first start after an update: the helper waits for the started marker.</summary>
    public static bool IsFirstStartAfterUpdate(IReadOnlyList<string> args) => args.Count == 1 && args[0] == UpdatedFlag;
}
