using System.IO.Compression;
using System.Security.Cryptography;

namespace TotkSync.Core.Recomp;

/// <summary>The downloaded installer archives and the unpacked installers in %LOCALAPPDATA%\TotkSync\recomp.</summary>
public static class RecompSetupFiles
{
    public const string InstallerExe = "TotK-Setup.exe";
    private const string SetupFolderPrefix = "TotK-Setup-";
    private const string SetupFolderSuffix = "-windows";
    private const string ExtractingPrefix = ".extracting-";
    private const int KeptSetupFolders = 2;

    public static string Sha256OfFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>
    /// Unpacks the release archive into recompDir/&lt;its single top folder&gt; and returns the path of TotK-Setup.exe.
    /// The archive must hold exactly one top folder named TotK-Setup-*-windows, no absolute or ".." paths, and the
    /// installer. It is unpacked into a temporary folder first and renamed only when complete; an existing folder of
    /// the same version is replaced. Throws InvalidDataException with the reason when the archive is refused.
    /// </summary>
    public static string Extract(string zipPath, string recompDir)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var top = SingleTopFolder(archive);
        var temp = Path.Combine(recompDir, ExtractingPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            ExtractInside(archive, temp);
            var unpacked = Path.Combine(temp, top);
            if (!File.Exists(Path.Combine(unpacked, InstallerExe)))
            {
                throw new InvalidDataException($"the archive has no {top}/{InstallerExe}");
            }
            var final = Path.Combine(recompDir, top);
            if (Directory.Exists(final))
            {
                Directory.Delete(final, recursive: true);
            }
            Directory.Move(unpacked, final);
            return Path.Combine(final, InstallerExe);
        }
        finally
        {
            DeleteQuietly(temp);
        }
    }

    /// <summary>
    /// Keeps the two newest unpacked installers (by the version in their name), the one just unpacked and every folder
    /// the installed game still uses for rebuilds; deletes older installers and leftovers of interrupted downloads.
    /// Failures are ignored: this is housekeeping.
    /// </summary>
    public static void Prune(string recompDir, string keep, IReadOnlyList<string> usedForRebuild)
    {
        if (!Directory.Exists(recompDir))
        {
            return;
        }
        var protectedFolders = usedForRebuild.Append(keep).Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var setups = Directory.EnumerateDirectories(recompDir)
            .Select(path => (Path: path, Version: VersionOfFolder(Path.GetFileName(path))))
            .Where(item => item.Version is not null)
            .OrderByDescending(item => item.Version!.Value)
            .ToList();
        var obsolete = setups.Skip(KeptSetupFolders).Select(item => item.Path)
            .Where(path => !protectedFolders.Contains(Normalize(path)));
        var leftovers = Directory.EnumerateDirectories(recompDir, ExtractingPrefix + "*")
            .Concat(Directory.EnumerateFiles(recompDir, "*.part"))
            .Concat(Directory.EnumerateFiles(recompDir, "*.zip"));
        foreach (var path in obsolete.Concat(leftovers).ToList())
        {
            DeleteQuietly(path);
        }
    }

    public static RecompVersion? VersionOfFolder(string name)
    {
        if (!name.StartsWith(SetupFolderPrefix, StringComparison.Ordinal) || !name.EndsWith(SetupFolderSuffix, StringComparison.Ordinal))
        {
            return null;
        }
        return RecompVersion.TryParse(name[SetupFolderPrefix.Length..^SetupFolderSuffix.Length]);
    }

    public static void DeleteQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Housekeeping only: a file in use is left for the next time.
        }
    }

    private static string SingleTopFolder(ZipArchive archive)
    {
        var tops = archive.Entries
            .Select(entry => entry.FullName.Replace('\\', '/'))
            .Where(name => name.Length > 0)
            .Select(name => name.Split('/')[0])
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (tops.Count != 1 || VersionOfFolder(tops[0]) is null || !archive.Entries.All(entry => entry.FullName.Replace('\\', '/').Contains('/')))
        {
            throw new InvalidDataException("the archive is not a single TotK-Setup-<version>-windows folder");
        }
        return tops[0];
    }

    private static void ExtractInside(ZipArchive archive, string destination)
    {
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(destination);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (Path.IsPathRooted(name) || name.Split('/').Any(part => part == ".."))
            {
                throw new InvalidDataException($"the archive has an unsafe path: {entry.FullName}");
            }
            var target = Path.GetFullPath(Path.Combine(destination, name));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"the archive has an unsafe path: {entry.FullName}");
            }
            if (name.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: false);
        }
    }

    private static string Normalize(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
}
