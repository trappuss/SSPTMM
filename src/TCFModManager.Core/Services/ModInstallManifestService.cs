using System.Text.Json;
using TCFModManager.Core.Models;

namespace TCFModManager.Core.Services;

// 
// Loads/saves the ModInstallManifest as JSON under &lt;app folder&gt;\Data\installed-mods.json.
// A corrupt or hand-edited manifest falls back to an empty one rather than blocking the app.
// 
public sealed class ModInstallManifestService
{
    private readonly string _filePath;

    public ModInstallManifestService(string? filePath = null)
    {
        // Optional path for testability, matching ModListStore's accepted deviation.
        _filePath = filePath ?? Path.Combine(AppPaths.DataDirectory, "installed-mods.json");
    }

    // Where the records are kept - the install journal sits beside it (InstallJournal).
    public string FilePath => _filePath;

    public ModInstallManifest Load()
    {
        if (!File.Exists(_filePath)) return new ModInstallManifest();

        try
        {
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<ModInstallManifest>(json) ?? new ModInstallManifest();
        }
        catch (JsonException)
        {
            // Kept aside before the next save writes an empty manifest over it (D18).
            SafeFile.PreserveDamaged(_filePath);
            return new ModInstallManifest();
        }
    }

    public void Save(ModInstallManifest manifest)
    {
        var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        SafeFile.WriteText(_filePath, json, keepBackups: true);
    }

    //
    // Creates or updates a manually-confirmed installed version for a matched mod - the Installed
    // page's "confirm/select/override version" and "mark up to date" actions all funnel through here.
    // If an app-managed record already exists (this app installed the mod itself), only its Version/
    // VersionId move - Files/Folders/IsAppManaged are carried over unchanged, since nothing about
    // what's on disk changed. Otherwise a fresh IsAppManaged: false record is written with no Files,
    // so it stays outside the app's own uninstall path.
    //
    public InstalledModRecord SetManualVersion(
        int modId, string? guid, string name, string version, int? versionId, IReadOnlyList<string> folders,
        bool isAddon = false, string? installPath = null)
    {
        var manifest = Load();
        var existing = manifest.FindFor(installPath, modId, isAddon);

        var record = new InstalledModRecord
        {
            ModId = modId,
            IsAddon = isAddon,
            Guid = guid ?? existing?.Guid,
            Name = existing?.Name ?? name,
            VersionId = versionId ?? existing?.VersionId,
            Version = version,
            InstalledAt = existing?.InstalledAt ?? DateTimeOffset.UtcNow,
            Files = existing?.Files ?? [],
            Folders = existing is { Folders.Count: > 0 } ? existing.Folders : folders.ToList(),
            Incomplete = existing?.Incomplete ?? false,
            IsAppManaged = existing?.IsAppManaged ?? false,
            Fingerprints = existing?.Fingerprints ?? [],
            // Fork (1.5.0): named, so that it is not read as another install's. Not on this app's own
            // record from before 1.19.0: removing it asks which install it is from.
            InstallPath = existing is { IsAppManaged: true } || string.IsNullOrWhiteSpace(installPath)
                ? existing?.InstallPath
                : InstallStamp.Of(installPath),
            Overwrote = existing?.Overwrote ?? [],

            // Fork: the archive sizes describe the version that was installed - kept while it still is.
            ArchiveBytes = SameVersion(existing, version, versionId) ? existing!.ArchiveBytes : null,
            ListedBytes = SameVersion(existing, version, versionId) ? existing!.ListedBytes : null,
            BuildId = SameVersion(existing, version, versionId) ? existing!.BuildId : null,
        };

        manifest.ReplaceFor(installPath, record);
        Save(manifest);

        return record;
    }

    //
    // Records a Monitor mode download the user has confirmed installing by hand.
    //
    // Over an app-managed record - a mod this app installed, then updated by hand - the record stays
    // app-managed and takes the download's file list. Keeping the old list would leave Remove
    // deleting the previous version's files and missing the new version's extras; the new list was
    // checked on disk by DownloadMatcher before the user was asked, so the app does know exactly what
    // is there. Anything else goes through SetManualVersion as an IsAppManaged: false record.
    //
    //
    // With installPath, every confirmed file still on disk is fingerprinted as it is now, so removal can
    // tell later whether it was changed (D21), and the record is stamped with that install (D17).
    // SPT's own files are never part of the record (D4).
    //
    private static bool SameVersion(InstalledModRecord? existing, string version, int? versionId) =>
        existing is not null
        && string.Equals(existing.Version, version, StringComparison.Ordinal)
        && (versionId is null || existing.VersionId == versionId);

    public InstalledModRecord ConfirmDownload(DownloadedModRecord download, string? installPath = null)
    {
        var manifest = Load();
        var existing = manifest.FindFor(installPath, download.ModId, download.IsAddon);

        if (existing is not { IsAppManaged: true })
        {
            return SetManualVersion(
                download.ModId, download.Guid, download.Name, download.Version, download.VersionId,
                download.ExpectedFolders, download.IsAddon, installPath);
        }

        var files = download.ExpectedFiles
            .Select(f => f.Path)
            .Where(p => !ProtectedInstallPaths.IsProtected(p))
            .ToList();

        var fingerprints = new List<FileFingerprint>();
        if (!string.IsNullOrWhiteSpace(installPath))
        {
            foreach (var path in files)
            {
                if (InstallPathGuard.CheckRecordedPath(installPath, path, out var full) is null
                    && FileFingerprint.Compute(full, path) is { } print)
                {
                    fingerprints.Add(print);
                }
            }
        }

        var record = new InstalledModRecord
        {
            ModId = download.ModId,
            IsAddon = download.IsAddon,
            Guid = download.Guid ?? existing.Guid,
            Name = existing.Name,
            VersionId = download.VersionId,
            Version = download.Version,
            BuildId = download.BuildId,
            InstalledAt = DateTimeOffset.UtcNow,
            Files = files,
            Folders = download.ExpectedFolders.Count > 0
                ? [.. download.ExpectedFolders]
                : InstalledModFolders.FromPlacedFiles(files),
            Incomplete = false,
            IsAppManaged = true,

            // The originals an earlier install replaced are still in Data and still owed back.
            Fingerprints = fingerprints,
            InstallPath = string.IsNullOrWhiteSpace(installPath) ? existing.InstallPath : InstallStamp.Of(installPath),
            Overwrote = existing.Overwrote,
        };

        manifest.ReplaceFor(installPath, record);
        Save(manifest);

        return record;
    }

    //
    // Undoes SetManualVersion, dropping the record entirely so the mod goes back to auto-detecting
    // its version from the files on disk. No-op for an app-managed record - that reflects a real
    // install, and clearing it would misrepresent what this app actually placed.
    //
    public void ClearManualVersion(int modId, bool isAddon = false, string? installPath = null)
    {
        var manifest = Load();
        var existing = manifest.FindFor(installPath, modId, isAddon);
        if (existing is null || existing.IsAppManaged) return;

        manifest.RemoveFor(installPath, modId, isAddon);
        Save(manifest);
    }

    //
    // Fork (1.5.0): called when <paramref name="next"/> is chosen instead of <paramref name="installPath"/>.
    // Names the install being left on the records that name none and whose mod is in it, switched on or
    // off: the ones from before 1.19.0, and every version set by hand before 1.5.0 (those list no files,
    // so their folders are looked for). Unnamed, they would be read as the next install's too.
    //
    // A version set by hand says nothing about files, so it goes on applying where it did: the next
    // install gets its own copy when it has the mod as well, and takes the record over when the folder
    // being left is gone - renamed or moved, most likely.
    //
    // Returns how many records were named or copied.
    //
    public int NameUnstamped(string? installPath, string? next = null)
    {
        if (string.IsNullOrWhiteSpace(installPath)) return 0;

        var manifest = Load();
        var stamp = InstallStamp.Of(installPath);
        var exists = Directory.Exists(installPath);
        var changed = 0;

        if (exists)
        {
            bool Exists(string relative) => File.Exists(Path.Combine(installPath, relative.Replace('/', Path.DirectorySeparatorChar)));

            var unnamed = manifest.Mods.Where(m => m.InstallPath is null).ToList();
            var folders = unnamed.Any(ByHand) ? FolderNames(installPath) : [];
            var here = unnamed
                .Where(m => ByHand(m)
                    ? InstalledModFolders.Placed(m, folders)
                    : m.Files.Any(f => Exists(f) || (DisabledModPaths.TryGetRelativeCounterpart(f, out var off) && Exists(off))))
                .ToList();

            var there = here.Any(ByHand) && Directory.Exists(next) ? FolderNames(next) : [];
            foreach (var record in here)
            {
                record.InstallPath = stamp;
                changed++;

                if (!ByHand(record) || !InstalledModFolders.Placed(record, there) || HasOwn(manifest, next!, record)) continue;

                var copy = JsonSerializer.Deserialize<InstalledModRecord>(JsonSerializer.Serialize(record))!;
                copy.InstallPath = InstallStamp.Of(next!);
                manifest.Mods.Add(copy);
                changed++;
            }
        }
        else if (Directory.Exists(next))
        {
            var left = manifest.Mods
                .Where(m => ByHand(m) && string.Equals(m.InstallPath, stamp, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var there = left.Count > 0 ? FolderNames(next) : [];
            foreach (var record in left.Where(m => InstalledModFolders.Placed(m, there) && !HasOwn(manifest, next, m)))
            {
                record.InstallPath = InstallStamp.Of(next);
                changed++;
            }
        }

        if (changed > 0) Save(manifest);
        return changed;
    }

    private static bool ByHand(InstalledModRecord record) => record is { IsAppManaged: false, Files.Count: 0 };

    private static bool HasOwn(ModInstallManifest manifest, string installPath, InstalledModRecord record) =>
        manifest.FindFor(installPath, record.ModId, record.IsAddon) is { InstallPath: not null };

    private static List<string> FolderNames(string installPath) =>
        [.. InstalledModScanner.Scan(installPath)
            .SelectMany(m => new[] { m.Name, Path.GetFileNameWithoutExtension(m.FolderPath), Path.GetFileName(m.FolderPath) })
            .OfType<string>()];
}
