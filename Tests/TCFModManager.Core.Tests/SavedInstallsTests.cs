using TCFModManager.Core.Models;
using TCFModManager.Core.Services;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork (1.5.3): the SPT folders in Options > General, and the settings that go with each.
public class SavedInstallsTests
{
    private const string Old = @"C:\Games\SPT4.1";
    private const string New = @"C:\Games\SPT5.0";

    private static bool Both(string path) => SavedInstalls.Same(path, Old) || SavedInstalls.Same(path, New);

    private static bool None(string path) => false;

    private static bool OldOnly(string path) => SavedInstalls.Same(path, Old);

    private static AppSettings InOld() => new()
    {
        SptInstallPath = Old,
        PlaysHere = false,
        RunsHeadlessClient = true,
        HeadlessLauncherPath = @"C:\Games\SPT4.1\Headless.exe",
        HeadlessClientFolder = @"C:\Games\Headless",
        DirectLaunchProfileId = "old-profile",
        PlayServerAddress = "203.0.113.7:6969",
    };

    [Fact]
    public void SwitchingAndBack_EachFolderKeepsItsOwnSettings()
    {
        var settings = InOld();

        SavedInstalls.Use(settings, New, Both, None);
        Assert.Equal(New, settings.SptInstallPath);
        Assert.Null(settings.PlaysHere);
        Assert.Null(settings.RunsHeadlessClient);
        Assert.Null(settings.HeadlessLauncherPath);
        Assert.Null(settings.HeadlessClientFolder);
        Assert.Null(settings.DirectLaunchProfileId);

        Assert.Null(settings.PlayServerAddress);

        settings.DirectLaunchProfileId = "new-profile";
        SavedInstalls.Use(settings, Old, Both, None);
        Assert.Equal("203.0.113.7:6969", settings.PlayServerAddress);
        Assert.False(settings.PlaysHere);
        Assert.True(settings.RunsHeadlessClient);
        Assert.Equal(@"C:\Games\SPT4.1\Headless.exe", settings.HeadlessLauncherPath);
        Assert.Equal(@"C:\Games\Headless", settings.HeadlessClientFolder);
        Assert.Equal("old-profile", settings.DirectLaunchProfileId);

        SavedInstalls.Use(settings, New, Both, None);
        Assert.Equal("new-profile", settings.DirectLaunchProfileId);
        Assert.Null(settings.HeadlessClientFolder);
        Assert.Equal([Old, New], settings.SavedInstalls.Select(i => i.Path));
    }

    [Fact]
    public void RenamedFolder_KeepsItsSettings()
    {
        var settings = InOld();

        // The old folder is gone: this is it, under another name.
        SavedInstalls.Use(settings, New, p => SavedInstalls.Same(p, New), OldOnly);

        Assert.Equal("old-profile", settings.DirectLaunchProfileId);
        Assert.Equal(@"C:\Games\Headless", settings.HeadlessClientFolder);
        Assert.Equal([New], settings.SavedInstalls.Select(i => i.Path));
    }

    [Fact]
    public void FolderOnAnUnpluggedDrive_StaysListedWithItsSettings()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, New, Both, None);
        SavedInstalls.Use(settings, Old, Both, None);

        SavedInstalls.Use(settings, New, p => SavedInstalls.Same(p, New), None);
        Assert.Null(settings.DirectLaunchProfileId);
        Assert.Equal(2, settings.SavedInstalls.Count);

        SavedInstalls.Use(settings, Old, Both, None);
        Assert.Equal("old-profile", settings.DirectLaunchProfileId);
    }

    [Fact]
    public void FolderAddedButNeverUsed_StartsWithNone()
    {
        var settings = InOld();
        Assert.True(SavedInstalls.Add(settings, New));

        SavedInstalls.Use(settings, New, Both, None);

        Assert.Null(settings.HeadlessClientFolder);
        Assert.Null(settings.DirectLaunchProfileId);
    }

    [Fact]
    public void SameFolderSavedAgain_ChangesNothing()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, Old, Both, None);
        SavedInstalls.Use(settings, @"c:\games\spt4.1\", Both, None);

        Assert.Equal("old-profile", settings.DirectLaunchProfileId);
        Assert.Single(settings.SavedInstalls);
    }

    [Fact]
    public void FolderWithoutSpt_IsNotListed()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, @"C:\Games\Typo", Both, None);

        Assert.Equal([Old], settings.SavedInstalls.Select(i => i.Path));
        SavedInstalls.Use(settings, Old, Both, None);
        Assert.Equal("old-profile", settings.DirectLaunchProfileId);
    }

    [Fact]
    public void ClearedPath_KeepsTheOldFoldersSettingsWithIt()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, null, Both, None);
        Assert.Null(settings.SptInstallPath);

        SavedInstalls.Use(settings, Old, Both, None);
        Assert.Equal("old-profile", settings.DirectLaunchProfileId);
    }

    [Fact]
    public void ClearedPath_ThenAnotherFolder_StartsWithNone()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, null, Both, None);
        SavedInstalls.Use(settings, New, Both, None);

        Assert.Null(settings.HeadlessClientFolder);
        Assert.Null(settings.DirectLaunchProfileId);
        Assert.Equal(@"C:\Games\Headless", SavedInstalls.Find(settings, Old)!.HeadlessClientFolder);
    }

    [Fact]
    public void UnpluggedAndNotListedYet_KeepsItsSettingsAndTheNewOneStartsWithNone()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, New, p => SavedInstalls.Same(p, New), None);

        Assert.Null(settings.HeadlessClientFolder);
        SavedInstalls.Use(settings, Old, Both, None);
        Assert.Equal("old-profile", settings.DirectLaunchProfileId);
    }

    [Fact]
    public void RenamedFolder_AddedThenSwitchedTo_KeepsItsSettings()
    {
        var settings = InOld();
        SavedInstalls.Add(settings, Old);
        SavedInstalls.Add(settings, New);
        SavedInstalls.Use(settings, New, p => SavedInstalls.Same(p, New), OldOnly);

        Assert.Equal("old-profile", settings.DirectLaunchProfileId);
    }

    [Fact]
    public void DeletedFolder_LeavesNothingToOneUsedBefore()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, New, Both, None);
        SavedInstalls.Use(settings, Old, Both, None);
        SavedInstalls.Use(settings, New, p => SavedInstalls.Same(p, New), OldOnly);

        Assert.Null(settings.HeadlessClientFolder);
        Assert.Null(settings.DirectLaunchProfileId);
    }

    [Fact]
    public void UndoFromAnOlderVersion_StaysWithTheFolderBeingLeft()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, New, Both, None);
        Assert.Equal(Old, settings.ListUndoInstall);

        SavedInstalls.Use(settings, Old, Both, None);
        Assert.Equal(Old, settings.ListUndoInstall);
    }

    [Fact]
    public void IsGone_NotForADriveThatIsNotThere()
    {
        Assert.False(SavedInstalls.IsGone(Path.GetTempPath()));
        Assert.True(SavedInstalls.IsGone(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));

        var free = Enumerable.Range('D', 23).Select(c => $@"{(char)c}:\").FirstOrDefault(d => !Directory.Exists(d));
        if (free is not null) Assert.False(SavedInstalls.IsGone(free + "SPT"));
    }

    [Fact]
    public void Remove_TakesOnlyThatFolderOff()
    {
        var settings = InOld();
        SavedInstalls.Use(settings, New, Both, None);

        Assert.True(SavedInstalls.Remove(settings, Old + @"\"));
        Assert.False(SavedInstalls.Remove(settings, Old));
        Assert.Equal([New], settings.SavedInstalls.Select(i => i.Path));
    }

    [Fact]
    public void ListSurvivesSaving()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ssptmm-installs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var service = new SettingsService(Path.Combine(dir, "settings.json"));
            var settings = InOld();
            SavedInstalls.Use(settings, New, Both, None);
            SavedInstalls.Find(settings, Old)!.Name = "4.1";
            service.Save(settings);

            var read = service.Load();
            SavedInstalls.Use(read, Old, Both, None);
            service.Save(read);

            read = service.Load();
            Assert.Equal("old-profile", read.DirectLaunchProfileId);
            Assert.Equal("4.1", SavedInstalls.Find(read, Old)!.Name);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData(null, Old)]
    public void NoPath_IsNoFolder(string? a, string? b) => Assert.False(SavedInstalls.Same(a, b));
}
