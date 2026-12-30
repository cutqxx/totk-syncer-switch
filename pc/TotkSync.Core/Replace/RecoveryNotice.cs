namespace TotkSync.Core.Replace;

/// <summary>
/// What the main window says after the launcher cleaned up an interrupted save replacement (the notes also go to
/// error.log). Notes of <see cref="LeftoverRecovery"/> that start with "Couldn't" or "Kept" mean something was left for
/// the user to look at.
/// </summary>
public sealed record RecoveryNotice(bool NeedsAttention, string Title, string Message)
{
    private static readonly string[] ProblemPrefixes = ["Couldn't", "Kept"];

    public static RecoveryNotice? From(IReadOnlyList<string> notes)
    {
        if (notes.Count == 0)
        {
            return null;
        }
        var needsAttention = notes.Any(IsProblem);
        var title = needsAttention
            ? "Couldn't fully clean up an interrupted save transfer"
            : "Cleaned up an interrupted save transfer";
        return new RecoveryNotice(needsAttention, title, $"{string.Join(" ", notes)} Details are in error.log.");
    }

    public static bool IsProblem(string note) => ProblemPrefixes.Any(prefix => note.StartsWith(prefix, StringComparison.Ordinal));
}
