using CommunityToolkit.Mvvm.ComponentModel;
using TCFModManager.App.Localization;
using TCFModManager.Core.Services;

namespace TCFModManager.App.ViewModels;

//
// Fork (1.5.3): Options' "Hide the BepInEx console". Not a setting of SSPTMM's: it is kept in the SPT
// folder's own BepInEx.cfg, so it is read again when the page opens or another folder is chosen.
//
public partial class OptionsViewModel
{
    private bool _readingConsole;

    [ObservableProperty]
    private bool _hideBepInExConsole;

    // Whether this folder's config has the setting; the row is not shown without it.
    [ObservableProperty]
    private bool _hasBepInExConsole;

    [ObservableProperty]
    private string? _bepInExConsoleError;

    partial void OnHideBepInExConsoleChanged(bool value)
    {
        if (_readingConsole) return;

        var error = BepInExConsole.SetShown(SptEnvironment.InstallPath, !value);
        ReadBepInExConsole();
        if (error is not null) BepInExConsoleError = LocalizationService.Text(Strings.Options_ConsoleErrorFormat, error);
    }

    public void ReadBepInExConsole()
    {
        _readingConsole = true;
        try
        {
            var shown = BepInExConsole.IsShown(SptEnvironment.InstallPath);
            HasBepInExConsole = shown is not null;
            HideBepInExConsole = shown == false;
            BepInExConsoleError = null;
        }
        finally
        {
            _readingConsole = false;
        }
    }
}
