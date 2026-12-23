using TCFModManager.Core.Models;

namespace TCFModManager.Core.Services;

//
// Pristine copies of the config files each mod version shipped, captured at install:
// <root>\<modId>[-addon]\<version>\<install-relative path>.
//
// The baseline is what lets an update tell a setting the user changed from a default the mod
// changed. It is captured, never derived - a two-way compare of the user's file against the new one
// can't separate the two, so a changed default would never reach anyone.
//
// Settings files, a few KB per mod. The current and the previous version are kept; anything older is
// pruned. A removed mod's baselines go with it.
//
public sealed class ConfigBaselineStore(string? root = null)
{
    public string Root { get; } = root ?? Path.Combine(AppPaths.DataDirectory, "ConfigBaselines");

    // Copies the named files, as they sit in the install right now, into the version's baseline.
    // Best-effort: a file that can't be copied just has no baseline, which the merge treats as "not
    // known" rather than as an error.
    public void Capture(string installPath, int modId, bool isAddon, string version, IEnumerable<string> relativePaths)
    {
        var versionDir = VersionDirectory(modId, isAddon, version);

        foreach (var relative in relativePaths)
        {
            var source = Path.Combine(installPath, ToNative(relative));
            if (!File.Exists(source)) continue;

            var destination = Path.Combine(versionDir, ToNative(relative));

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("Configs", $"couldn't record the shipped copy of {relative}: {ex.Message}");
            }
        }
    }

    //
    // Fork (1.5.0): the version a record's shipped copies are kept under, with its install: "1.0.0@" and
    // a short hash of the folder. Two installs can hold different files under one version - its 4.1 and
    // its 5.0 file, or one uploaded again in between - and each is compared with its own.
    //
    public static string KeyOf(InstalledModRecord record) => record.Version + Mark(record.InstallPath);

    private static string Mark(string? stamp) => stamp is null
        ? string.Empty
        : "@" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(stamp.ToLowerInvariant())))[..8].ToLowerInvariant();

    /// <summary>Fork (1.5.0): as <see cref="KeyOf"/>, or the plain version when the copies were made
    /// before 1.5.0.</summary>
    public string HeldKeyOf(InstalledModRecord record)
    {
        var key = KeyOf(record);
        return Directory.Exists(VersionDirectory(record.ModId, record.IsAddon, key)) ? key : record.Version;
    }

    // The shipped copy of one file for one version, or null when none was captured.
    public string? Find(int modId, bool isAddon, string? version, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(version)) return null;

        var path = Path.Combine(VersionDirectory(modId, isAddon, version), ToNative(relativePath));
        return File.Exists(path) ? path : null;
    }

    //
    // Fork (1.4.9): moves one version's shipped copies aside, for an install of that same version
    // over itself (Get again, a re-uploaded file). Capture is about to write the new file's copies
    // into the same place, and what the old file shipped has to be read after that. Returns the
    // folder they are in now, or null when there were none.
    //
    public string? SetAside(int modId, bool isAddon, string version)
    {
        var versionDir = VersionDirectory(modId, isAddon, version);
        if (!Directory.Exists(versionDir)) return null;

        var aside = versionDir + ".before";
        try
        {
            TryDelete(aside);
            Directory.Move(versionDir, aside);
            return aside;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Configs", $"couldn't set the shipped copies of {version} aside: {ex.Message}");
            return null;
        }
    }

    /// <summary>The shipped copy of one file in a folder SetAside returned, or null.</summary>
    public static string? FindIn(string asideFolder, string relativePath)
    {
        var path = Path.Combine(asideFolder, ToNative(relativePath));
        return File.Exists(path) ? path : null;
    }

    public static void Discard(string? asideFolder)
    {
        if (asideFolder is not null) TryDelete(asideFolder);
    }

    // Drops every version of this mod's baseline except the ones named.
    public void Prune(int modId, bool isAddon, params string?[] keepVersions) =>
        Prune(modId, isAddon, null, false, keepVersions);

    //
    // Fork (1.5.0): only what is <paramref name="installPath"/>'s. Another install's copies stay, the
    // ones it holds for Go back among them; so do the ones that name no install while another install
    // has the mod (<paramref name="elsewhere"/>), as they may be its.
    //
    public void Prune(int modId, bool isAddon, string? installPath, bool elsewhere, params string?[] keepVersions)
    {
        var mine = Mark(installPath);
        var modDir = ModDirectory(modId, isAddon);
        if (!Directory.Exists(modDir)) return;

        var keep = keepVersions
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => SafeSegment(v!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in Directory.EnumerateDirectories(modDir))
        {
            var name = Path.GetFileName(dir);
            if (keep.Contains(name)) continue;
            if (name.Contains('@') ? mine.Length == 0 || !name.Contains(mine, StringComparison.OrdinalIgnoreCase) : elsewhere) continue;
            TryDelete(dir);
        }
    }

    /// <summary>Fork (1.5.0): the copies kept for one install folder are another's now - it was renamed
    /// or moved, or with <paramref name="copy"/> copied, and both have them.</summary>
    public void HandOver(int modId, bool isAddon, string from, string to, bool copy)
    {
        var modDir = ModDirectory(modId, isAddon);
        if (!Directory.Exists(modDir)) return;

        foreach (var dir in Directory.GetDirectories(modDir, "*" + Mark(from)))
        {
            var renamed = Path.Combine(modDir, Path.GetFileName(dir).Replace(Mark(from), Mark(to), StringComparison.OrdinalIgnoreCase));
            try
            {
                if (Directory.Exists(renamed)) continue;
                if (!copy)
                {
                    Directory.Move(dir, renamed);
                    continue;
                }

                foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(renamed, Path.GetRelativePath(dir, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("Configs", $"couldn't hand over {dir}: {ex.Message}");
            }
        }
    }

    public void Remove(int modId, bool isAddon) => TryDelete(ModDirectory(modId, isAddon));

    private string ModDirectory(int modId, bool isAddon) =>
        Path.Combine(Root, isAddon ? $"{modId}-addon" : modId.ToString());

    private string VersionDirectory(int modId, bool isAddon, string version) =>
        Path.Combine(ModDirectory(modId, isAddon), SafeSegment(version));

    private static string ToNative(string relative) => relative.Replace('/', Path.DirectorySeparatorChar);

    private static string SafeSegment(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return cleaned.Length == 0 ? "unknown" : cleaned;
    }

    private static void TryDelete(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("Configs", $"couldn't prune {dir}: {ex.Message}");
        }
    }
}
