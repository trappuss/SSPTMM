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
    // install gets its own copy when it has the mod as well.
    //
    // Returns how many records were named or copied.
    //
    public int NameUnstamped(string? installPath, string? next = null)
    {
        if (string.IsNullOrWhiteSpace(installPath) || !Directory.Exists(installPath)) return 0;

        var first = Load().Mods.Where(m => m.InstallPath is null).ToList();
        if (first.Count == 0) return 0;

        // The folders before the records are read to be changed: a scan takes a while, and an install
        // that is running saves its record meanwhile.
        var folders = first.Any(ByHand) ? FolderNames(installPath) : [];
        var there = first.Any(ByHand) && Directory.Exists(next) ? FolderNames(next) : [];

        var manifest = Load();
        var here = manifest.Mods
            .Where(m => m.InstallPath is null && (ByHand(m) ? InstalledModFolders.Placed(m, folders) : m.Files.Any(f => PlaceOf(installPath, f) is not null)))
            .ToList();
        var changed = here.Count;

        foreach (var record in here)
        {
            record.InstallPath = InstallStamp.Of(installPath);
            if (!ByHand(record) || !InstalledModFolders.Placed(record, there) || HasOwn(manifest, next!, record)) continue;

            var copy = JsonSerializer.Deserialize<InstalledModRecord>(JsonSerializer.Serialize(record))!;
            copy.InstallPath = InstallStamp.Of(next!);
            manifest.Mods.Add(copy);
            changed++;
        }

        if (changed > 0) Save(manifest);
        return changed;
    }

    //
    // Fork (1.5.0): the SPT folder was renamed or moved. The records of a folder that is gone become
    // <paramref name="installPath"/>'s when their mods are in it - the very files, by fingerprint. A
    // record without any, or a version set by hand, has only names to go by, which another install with
    // the same mod has too: those only when the folder being left (<paramref name="left"/>) is the one
    // that is gone. Without it an update would go in as if nothing were there: the
    // old version's files would stay, and edited configs go back to the mod's own.
    //
    // When the other folder is still there, or on a drive that isn't now, this one was copied from it:
    // it gets records of its own then, for the mods whose DLLs are the same files, all of them.
    //
    public int AdoptMoved(string? installPath, ConfigBaselineStore baselines, string? left = null)
    {
        if (string.IsNullOrWhiteSpace(installPath) || !Directory.Exists(installPath)) return 0;

        var stamp = InstallStamp.Of(installPath);
        var leaving = string.IsNullOrWhiteSpace(left) ? null : InstallStamp.Of(left);
        var gone = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        bool IsGone(string path) => gone.TryGetValue(path, out var known)
            ? known
            : gone[path] = Directory.Exists(Path.GetPathRoot(path)) && !Directory.Exists(path);

        bool MayBeMine(ModInstallManifest manifest, InstalledModRecord m) =>
            m.InstallPath is { } path && !string.Equals(path, stamp, StringComparison.OrdinalIgnoreCase)
            && !HasOwn(manifest, installPath, m)
            && (m.Fingerprints.Count > 0 || string.Equals(path, leaving, StringComparison.OrdinalIgnoreCase))
            && (ByHand(m) ? IsGone(path) : m.Files.Any(f => PlaceOf(installPath, f) is not null));

        var before = Load();
        var orphans = before.Mods.Where(m => MayBeMine(before, m)).ToList();
        if (orphans.Count == 0) return 0;

        var folders = orphans.Any(ByHand) ? FolderNames(installPath) : [];
        var mine = orphans
            .Where(m => ByHand(m) ? InstalledModFolders.Placed(m, folders) : IsGone(m.InstallPath!) ? HasFilesOf(installPath, m) : IsCopyOf(installPath, m, before))
            .Select(m => (m.ModId, m.IsAddon, m.InstallPath, m.Version))
            .ToHashSet();

        // Read again, as above. Two folders that are both gone can each have left a record of a mod.
        var manifest = Load();
        var moved = new List<(InstalledModRecord Record, string From, bool Copied)>();
        foreach (var record in manifest.Mods.Where(m => mine.Contains((m.ModId, m.IsAddon, m.InstallPath, m.Version))).ToList())
        {
            if (HasOwn(manifest, installPath, record)) continue;
            var from = record.InstallPath!;
            var own = record;
            if (!IsGone(from))
            {
                own = JsonSerializer.Deserialize<InstalledModRecord>(JsonSerializer.Serialize(record))!;
                manifest.Mods.Add(own);
            }

            own.InstallPath = stamp;
            moved.Add((own, from, own != record));
        }

        if (moved.Count == 0) return 0;
        Save(manifest);
        foreach (var (record, from, copied) in moved) baselines.HandOver(record.ModId, record.IsAddon, from, stamp, copied);
        return moved.Count;
    }

    // The files a record lists, as that install placed them: its DLLs, or for a mod without any, one of
    // its files. Configs get edited and are no sign either way.
    private static bool HasFilesOf(string installPath, InstalledModRecord record)
    {
        if (record.Fingerprints.Count == 0) return true;

        var dlls = record.Fingerprints.Where(p => p.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList();
        return (dlls.Count > 0 ? dlls : record.Fingerprints).Any(p => IsSameFile(installPath, p));
    }

    // Every DLL, or for a mod without any every file but the configs: a mod may write to the rest. Leaving
    // out what another mod here has as well, which stays when this one is unsubscribed and would bring its
    // record back.
    private static bool IsCopyOf(string installPath, InstalledModRecord record, ModInstallManifest manifest)
    {
        var others = manifest.ModsFor(installPath)
            .Where(m => m.ModId != record.ModId || m.IsAddon != record.IsAddon)
            .SelectMany(m => m.Files)
            .Concat(ModConfigFiles.InRecord(record))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var own = record.Fingerprints
            .Where(p => !others.Contains(p.Path) && !p.Path.StartsWith("BepInEx/config/", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var dlls = own.Where(p => p.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList();
        return own.Count > 0 && (dlls.Count > 0 ? dlls : own).TrueForAll(p => IsSameFile(installPath, p));
    }

    private static bool IsSameFile(string installPath, FileFingerprint print) =>
        PlaceOf(installPath, print.Path) is { } file
        && string.Equals(FileFingerprint.Compute(file, print.Path)?.Sha256, print.Sha256, StringComparison.OrdinalIgnoreCase);

    // Where a recorded file is, switched on or off; null when it is not there.
    private static string? PlaceOf(string installPath, string relative)
    {
        string Full(string path) => Path.Combine(installPath, path.Replace('/', Path.DirectorySeparatorChar));

        if (File.Exists(Full(relative))) return Full(relative);
        return DisabledModPaths.TryGetRelativeCounterpart(relative, out var off) && File.Exists(Full(off)) ? Full(off) : null;
    }

    private static bool ByHand(InstalledModRecord record) => record is { IsAppManaged: false, Files.Count: 0 };

    private static bool HasOwn(ModInstallManifest manifest, string installPath, InstalledModRecord record) =>
        manifest.FindFor(installPath, record.ModId, record.IsAddon) is { InstallPath: not null };

    private static List<string> FolderNames(string installPath) =>
        [.. InstalledModScanner.Scan(installPath)
            .SelectMany(m => new[] { m.Name, Path.GetFileNameWithoutExtension(m.FolderPath), Path.GetFileName(m.FolderPath) })
            .OfType<string>()];
}
