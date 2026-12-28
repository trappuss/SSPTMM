namespace TCFModManager.Core.Services;

//
// Fork (1.5.3): the text window BepInEx opens beside the game - [Logging.Console] Enabled in
// BepInEx\config\BepInEx.cfg. SPT 5.0.0 ships with it on, 4.1 and 5.0.1 with it off. BepInEx reads it when the
// game starts, and writes its log file either way.
//
public static class BepInExConsole
{
    private const string Section = "Logging.Console";
    private const string Key = "Enabled";

    /// <summary>Whether the console shows in this SPT folder. Null when its config doesn't say.</summary>
    public static bool? IsShown(string? installPath)
    {
        try
        {
            return ConfigPath(installPath) is { } path && Find(BepInExConfigFile.Parse(File.ReadAllText(path))) is { } setting
                && bool.TryParse(setting.Value, out var shown) ? shown : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Debug("BepInEx", $"couldn't read the console setting: {ex.Message}");
            return null;
        }
    }

    /// <summary>Changes that one value and leaves the rest of the file as it is. The error, or null
    /// when it is set.</summary>
    public static string? SetShown(string? installPath, bool shown)
    {
        try
        {
            if (ConfigPath(installPath) is not { } path) return string.Empty;

            var file = BepInExConfigFile.Parse(File.ReadAllText(path));
            if (Find(file) is not { } setting) return string.Empty;

            setting.Value = shown ? "true" : "false";
            if (file.IsModified) SafeFile.WriteText(path, file.ToText());
            AppLog.Info("BepInEx", $"console {(shown ? "shown" : "hidden")} in {path}");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("BepInEx", $"couldn't change the console setting: {ex.Message}");
            return ex.Message;
        }
    }

    private static string? ConfigPath(string? installPath)
    {
        if (string.IsNullOrWhiteSpace(installPath)) return null;

        var path = Path.Combine(SptInstallationService.ToGameRoot(installPath) ?? installPath, "BepInEx", "config", "BepInEx.cfg");
        return File.Exists(path) ? path : null;
    }

    private static BepInExConfigSetting? Find(BepInExConfigFile file) =>
        file.Settings.FirstOrDefault(s => s.Section == Section && s.Key == Key);
}
