using System.Text.Json;
using TCFModManager.Core.Models;

namespace TCFModManager.Core.Services;

//
// Loads/saves the DownloadLedger under <app folder>\Data\downloads.json, the same way
// ModInstallManifestService handles installed-mods.json. A corrupt file falls back to an empty
// ledger: the archives are still in the user's folder, and the worst case is a hand install that
// goes unconfirmed until the mod is downloaded again.
//
// One entry per (ModId, IsAddon) - for each install since Fork 1.5.0. A newer download replaces the older one whatever its state, since
// only the newest can be what is on disk now - and that replacement is the only pruning there is.
//
public sealed class DownloadLedgerService
{
    private readonly string _filePath;

    public DownloadLedgerService(string? filePath = null)
    {
        // Optional path for testability, matching ModListStore's accepted deviation.
        _filePath = filePath ?? Path.Combine(AppPaths.DataDirectory, "downloads.json");
    }

    public DownloadLedger Load()
    {
        if (!File.Exists(_filePath)) return new DownloadLedger();

        try
        {
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<DownloadLedger>(json) ?? new DownloadLedger();
        }
        catch (JsonException)
        {
            SafeFile.PreserveDamaged(_filePath);
            return new DownloadLedger();
        }
    }

    public void Save(DownloadLedger ledger)
    {
        var json = JsonSerializer.Serialize(ledger, new JsonSerializerOptions { WriteIndented = true });
        SafeFile.WriteText(_filePath, json, keepBackups: true);
    }

    // Adds a download, replacing any earlier entry for the same mod or addon.
    public void Record(DownloadedModRecord record)
    {
        var ledger = Load();
        ledger.Downloads.RemoveAll(d => d.ModId == record.ModId && d.IsAddon == record.IsAddon && IsFor(d, record.InstallPath));
        ledger.Downloads.Add(record);
        Save(ledger);
    }

    // Fork (1.5.0): saved for this install, or either side doesn't say which, or its folder is gone -
    // renamed or moved, most likely.
    private static bool IsFor(DownloadedModRecord download, string? installPath) =>
        download.InstallPath is null || string.IsNullOrWhiteSpace(installPath)
        || string.Equals(download.InstallPath, InstallStamp.Of(installPath), StringComparison.OrdinalIgnoreCase)
        || !Directory.Exists(download.InstallPath);

    public DownloadedModRecord? Find(int modId, bool isAddon, string? installPath = null) =>
        Load().Downloads.LastOrDefault(d => d.ModId == modId && d.IsAddon == isAddon && IsFor(d, installPath));

    public List<DownloadedModRecord> Pending(string? installPath = null) =>
        [.. Load().Downloads.Where(d => d.State == DownloadState.Pending && IsFor(d, installPath))];

    //
    // Moves one download to Confirmed or Dismissed. Keyed on the version as well as the mod, so a
    // prompt answered after a newer download has replaced the entry doesn't settle the new one.
    // Returns false when there was no such entry.
    //
    public bool SetState(int modId, bool isAddon, string version, DownloadState state, string? installPath = null)
    {
        var ledger = Load();
        // Fork (1.5.0): all of them - a folder that is gone can have left one beside this install's.
        var entries = ledger.Downloads.Where(d =>
            d.ModId == modId && d.IsAddon == isAddon && string.Equals(d.Version, version, StringComparison.Ordinal)
            && IsFor(d, installPath)).ToList();
        if (entries.Count == 0) return false;

        foreach (var entry in entries) entry.State = state;
        Save(ledger);
        return true;
    }
}
