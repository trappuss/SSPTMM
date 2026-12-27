using TCFModManager.Core.Models;

namespace TCFModManager.Core.Services;

//
// Fork (1.5.3): the SPT folders kept in Options > General, and what goes with each of them when
// another is chosen. The settings of the folder in use stay where they always were in settings.json
// (an older version reads them there); an entry holds them only while its folder is not in use.
//
public static class SavedInstalls
{
    /// <summary>Whether two paths name the same folder. No path is no folder: never the same.</summary>
    public static bool Same(string? a, string? b) =>
        Normal(a) is { } x && Normal(b) is { } y && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);

    public static SavedInstall? Find(AppSettings settings, string? path) =>
        settings.SavedInstalls.FirstOrDefault(i => Same(i.Path, path));

    /// <summary>Puts a folder on the list. False when it is there already, or is no path.</summary>
    public static bool Add(AppSettings settings, string? path)
    {
        if (Normal(path) is not { } normal || Find(settings, normal) is not null) return false;

        settings.SavedInstalls.Add(new SavedInstall { Path = normal });
        return true;
    }

    /// <summary>Takes a folder off the list. Nothing on disk, and no install record, is touched.</summary>
    public static bool Remove(AppSettings settings, string? path) =>
        settings.SavedInstalls.RemoveAll(i => Same(i.Path, path)) > 0;

    /// <summary>
    /// Makes <paramref name="path"/> the folder in use: what belongs to the folder being left is kept
    /// with it, and what was kept with the new one comes back. <paramref name="isInstall"/> says
    /// whether a folder holds SPT now; only one that does is put on the list by itself.
    /// <paramref name="isGone"/>: see <see cref="IsGone"/>.
    /// </summary>
    public static void Use(AppSettings settings, string? path, Func<string, bool> isInstall, Func<string, bool> isGone)
    {
        var from = string.IsNullOrWhiteSpace(settings.SptInstallPath) ? null : settings.SptInstallPath;
        settings.SptInstallPath = path;

        var next = string.IsNullOrWhiteSpace(path) ? null : path;
        if (Same(from, next))
        {
            if (isInstall(next!)) Add(settings, next);
            return;
        }

        // A collection applied before 1.5.3 didn't say where. The folder in use since is the best guess.
        settings.ListUndoInstall ??= from;

        var gone = from is not null && isGone(from);
        if (from is not null && !gone && (isInstall(from) || HasOwn(settings))) Add(settings, from);

        var left = Find(settings, from);
        if (left is not null) Keep(settings, left);

        if (next is null)
        {
            // Kept with its folder, so not left lying for whichever is chosen next.
            if (left is not null) Restore(settings, new SavedInstall());
            return;
        }

        //
        // The folder being left is gone when SPT was renamed or moved: one never used before is it under
        // another name, and its settings stay. Otherwise a folder starts with its own, or with none.
        //
        var known = Find(settings, next);
        if (known is { Used: true }) Restore(settings, known);
        else if (from is not null && !gone) Restore(settings, new SavedInstall());

        if (known is null && isInstall(next)) Add(settings, next);
    }

    /// <summary>Whether a folder is no longer there though its drive is: renamed, moved or deleted. One
    /// on a drive that isn't connected is not gone.</summary>
    public static bool IsGone(string path) => Directory.Exists(Path.GetPathRoot(path)) && !Directory.Exists(path);

    private static bool HasOwn(AppSettings settings) =>
        settings.PlaysHere is not null || settings.RunsHeadlessClient is not null || settings.HeadlessLauncherPath is not null
        || settings.HeadlessClientFolder is not null || settings.DirectLaunchProfileId is not null
        || settings.PlayServerAddress is not null;

    private static void Keep(AppSettings settings, SavedInstall install)
    {
        install.Used = true;
        install.PlaysHere = settings.PlaysHere;
        install.RunsHeadlessClient = settings.RunsHeadlessClient;
        install.HeadlessLauncherPath = settings.HeadlessLauncherPath;
        install.HeadlessClientFolder = settings.HeadlessClientFolder;
        install.DirectLaunchProfileId = settings.DirectLaunchProfileId;
        install.PlayServerAddress = settings.PlayServerAddress;
    }

    private static void Restore(AppSettings settings, SavedInstall install)
    {
        settings.PlaysHere = install.PlaysHere;
        settings.RunsHeadlessClient = install.RunsHeadlessClient;
        settings.HeadlessLauncherPath = install.HeadlessLauncherPath;
        settings.HeadlessClientFolder = install.HeadlessClientFolder;
        settings.DirectLaunchProfileId = install.DirectLaunchProfileId;
        settings.PlayServerAddress = install.PlayServerAddress;
    }

    private static string? Normal(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            // Typed into something that is no path at all.
            return path.Trim();
        }
    }
}
