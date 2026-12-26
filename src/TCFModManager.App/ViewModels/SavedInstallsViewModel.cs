using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using TCFModManager.App.Localization;
using TCFModManager.App.Services;
using TCFModManager.App.Views;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;

namespace TCFModManager.App.ViewModels;

// Fork (1.5.3): one SPT folder on the list - see SavedInstallsViewModel.
public sealed partial class SavedInstallItem : LocalizedViewModel
{
    private readonly Action<SavedInstallItem> _renamed;

    public SavedInstallItem(SavedInstall install, bool isCurrent, Action<SavedInstallItem> renamed)
    {
        Path = install.Path;
        IsCurrent = isCurrent;
        FolderName = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(install.Path)) is { Length: > 0 } name
            ? name
            : install.Path;
        _name = install.Name ?? string.Empty;
        _renamed = renamed;
    }

    public string Path { get; }

    public string FolderName { get; }

    public bool IsCurrent { get; }

    // As typed; empty is the folder's own name.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string _name;

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? FolderName : Name.Trim();

    // Null until the folder has been looked at.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSwitch), nameof(Problem), nameof(MenuText))]
    private bool? _exists;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VersionText), nameof(Problem), nameof(MenuText))]
    private string? _version;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModsText))]
    private int? _modCount;

    public bool CanSwitch => !IsCurrent && Exists != false;

    public string? VersionText => Version is null ? null : LocalizationService.Text(Strings.Browse_SptPlainFormat, Version);

    public string? ModsText => ModCount is { } count ? Strings.SavedInstalls_Mods(count) : null;

    public string? Problem => Exists switch
    {
        false => Strings.SavedInstalls_Missing,
        true when Version is null => Strings.SavedInstalls_NoSpt,
        _ => null,
    };

    public string MenuText => (Problem ?? VersionText) is { } about
        ? LocalizationService.Text(IsCurrent ? Strings.SavedInstalls_MenuInUseFormat : Strings.SavedInstalls_MenuFormat, DisplayName, about)
        : DisplayName;

    partial void OnNameChanged(string value)
    {
        OnPropertyChanged(nameof(MenuText));
        _renamed(this);
    }
}

//
// Fork (1.5.3): the SPT folders used on this PC - Options > General and the switcher at the top of
// the window. Changing folder is SptEnvironmentViewModel's; this holds the list and what it shows.
//
public sealed partial class SavedInstallsViewModel : LocalizedViewModel
{
    private readonly SettingsService _settings = new();

    private int _look;

    public SavedInstallsViewModel()
    {
        AppServices.SptEnvironment.Switched += (_, _) => _ = RefreshAsync();
    }

    public ObservableCollection<SavedInstallItem> Items { get; } = [];

    // The folder in use, for the button at the top; the list's own name while it is none of them.
    public string CurrentName => Items.FirstOrDefault(i => i.IsCurrent)?.DisplayName ?? Strings.SavedInstalls_Title;

    public bool HasSeveral => Items.Count > 1;

    // Mods are counted only once Options has shown the list: it reads every mod in every folder.
    public bool CountsMods { get; set; }

    /// <summary>Reads the list again, then each folder's version and mods off the UI thread.</summary>
    public async Task RefreshAsync()
    {
        var look = ++_look;
        var inUse = AppServices.SptEnvironment.InstallPath;
        var before = Items.ToList();

        Items.Clear();
        foreach (var install in _settings.Load().SavedInstalls)
        {
            var item = new SavedInstallItem(install, SavedInstalls.Same(install.Path, inUse), Renamed);

            // What was known stands until the folder has been read again, so rows don't blink.
            if (before.FirstOrDefault(b => SavedInstalls.Same(b.Path, install.Path)) is { } old)
            {
                item.Exists = old.Exists;
                item.Version = old.Version;
                item.ModCount = old.ModCount;
            }

            Items.Add(item);
        }

        Announce();

        foreach (var item in Items.ToList())
        {
            // On the UI thread, as Subscribed items does: a read elsewhere could make a save fail.
            var records = CountsMods ? AppServices.InstallManifest.Load().ModsFor(item.Path) : null;
            var mods = AppServices.ModCache.AllMods;
            var addons = AppServices.Addons.AllAddons;

            (bool Exists, string? Version, int? Mods) found;
            try
            {
                found = await Task.Run(() => Read(item.Path, records, mods, addons));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("InstallPath", $"couldn't read {item.Path}: {ex.Message}");
                continue;
            }

            if (look != _look) return;

            item.Exists = found.Exists;
            item.Version = found.Version;
            if (CountsMods) item.ModCount = found.Mods;
        }
    }

    private static (bool, string?, int?) Read(
        string path, IReadOnlyList<InstalledModRecord>? records, IReadOnlyList<Mod> mods, IReadOnlyList<Addon> addons)
    {
        if (!Directory.Exists(path)) return (false, null, null);

        var version = SptInstallationService.GetInstalledVersion(path).Version;
        if (version is null || records is null) return (true, version, null);

        // Counted as Subscribed items counts them: a mod's client and server halves are one mod.
        var cards = InstalledModCardViewModel.BuildFrom(
            InstalledModScanner.Scan(path), mods, version, records, addons, addonsInModFolders: true);
        return (true, version, cards.Count(c => !c.IsAddon));
    }

    private void Announce()
    {
        OnPropertyChanged(nameof(CurrentName));
        OnPropertyChanged(nameof(HasSeveral));
    }

    private void Renamed(SavedInstallItem item)
    {
        var settings = _settings.Load();
        if (SavedInstalls.Find(settings, item.Path) is not { } install) return;

        install.Name = string.IsNullOrWhiteSpace(item.Name) ? null : item.Name.Trim();
        _settings.Save(settings);
        OnPropertyChanged(nameof(CurrentName));
    }

    [RelayCommand]
    private static void Switch(SavedInstallItem? item)
    {
        if (item is not { IsCurrent: false }) return;

        if (!Directory.Exists(item.Path))
        {
            item.Exists = false;
            SteamMessageBox.Show(LocalizationService.Text(Strings.SavedInstalls_MissingFormat, item.Path), Strings.SavedInstalls_Title);
            return;
        }

        if (AppServices.SptEnvironment.TrySetInstallPath(item.Path)) OptionsViewModel.PromptForInstallRoleIfNeeded();
    }

    [RelayCommand]
    private async Task RemoveAsync(SavedInstallItem? item)
    {
        if (item is not { IsCurrent: false }) return;

        var settings = _settings.Load();
        if (SavedInstalls.Remove(settings, item.Path)) _settings.Save(settings);
        AppLog.Info("InstallPath", $"{item.Path} taken off the saved installs");
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        var dialog = new OpenFolderDialog { Title = Strings.Options_InstallPathPickerTitle };
        if (dialog.ShowDialog() != true) return;

        var path = SptInstallationService.ToGameRoot(dialog.FolderName);
        if (string.IsNullOrWhiteSpace(path) || !SptInstallationService.GetInstalledVersion(path).Found)
        {
            SteamMessageBox.Show(LocalizationService.Text(Strings.SavedInstalls_NotSptFormat, dialog.FolderName), Strings.SavedInstalls_Title);
            return;
        }

        var settings = _settings.Load();
        if (SavedInstalls.Add(settings, path)) _settings.Save(settings);
        await RefreshAsync();
    }
}
