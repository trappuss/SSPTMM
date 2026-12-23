using System.Net;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;
using Xunit;

namespace TCFModManager.Core.Tests;

//
// Fork (1.5.0): one copy of SSPTMM, two SPT installs - each keeps its own record of the same mod.
//
public class ForkTwoInstallsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ssptmm-two-" + Guid.NewGuid().ToString("N"));
    private readonly string _old;
    private readonly string _new;
    private readonly ModInstallManifestService _manifest;
    private readonly ConfigBaselineStore _baselines;
    private readonly InstallTarget _target = new(2_900_000 + Random.Shared.Next(0, 90_000), false, "Mod", null, null, null);

    private const string Dll = "BepInEx/plugins/Mod/mod.dll";
    private const string Cfg = "SPT/user/mods/Mod/config/config.json";

    public ForkTwoInstallsTests()
    {
        _old = NewInstall("spt41");
        _new = NewInstall("spt50");
        _manifest = new ModInstallManifestService(Path.Combine(_root, "installed-mods.json"));
        _baselines = new ConfigBaselineStore(Path.Combine(_root, "baselines"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }

        var kept = Path.Combine(AppPaths.DataDirectory, ModInstallService.OverwrittenDirectoryName, _target.Id.ToString());
        try { if (Directory.Exists(kept)) Directory.Delete(kept, recursive: true); }
        catch (IOException) { }
    }

    private string NewInstall(string name)
    {
        var install = Path.Combine(_root, name);
        Write(install, "EscapeFromTarkov.exe", "game");
        Write(install, "SPT/SPT.Server.exe", "server");
        return install;
    }

    private static string Full(string install, string relative) =>
        Path.Combine(install, relative.Replace('/', Path.DirectorySeparatorChar));

    private static void Write(string install, string relative, string content)
    {
        var full = Full(install, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private static string Read(string install, string relative) => File.ReadAllText(Full(install, relative));

    private sealed class ArchiveHandler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    private ModInstallService Service(byte[]? archive = null) => new(
        new ModDownloadService(new HttpClient(new ArchiveHandler(archive ?? []))),
        _manifest,
        new ConfigCarryOver(_baselines),
        removedMods: new RemovedMods(() => RemovedModsRetention.UntilCleared));

    private Task<ModInstallResult> Install(string install, string version, int? build = null) =>
        Service(ArchiveFileTests.Zip([(Dll, "dll " + version), (Cfg, $"{{\"v\":\"{version}{build}\",\"mine\":0}}")]))
            .InstallAsync(_target, Version(version, build), install);

    // With a build: the one picked out of a version that has two.
    private static ModVersion Version(string version, int? build)
    {
        const string link = "https://example.test/a";
        var listed = new ModVersion { Id = 1, Version = version, Link = link };
        if (build is not { } id) return listed;

        listed.Builds =
        [
            new ModVersionBuild { Id = id, Link = link, SptVersionConstraint = "~4.1.0" },
            new ModVersionBuild { Id = id + 100, Link = link, SptVersionConstraint = "~5.0.0" },
        ];
        return ModBuilds.ForSpt(listed, "4.1.6");
    }

    // What the mod's file for this install shipped as its config.
    private string? Shipped(string install) =>
        _baselines.Find(_target.Id, false, _baselines.HeldKeyOf(RecordIn(install)!), Cfg);

    private InstalledModRecord? RecordIn(string install) => _manifest.Load().FindFor(install, _target.Id, false);

    [Fact]
    public async Task A_mod_installs_updates_and_goes_in_one_install_without_touching_the_other()
    {
        await Install(_old, "1.0.0");
        await Install(_new, "2.0.0");
        Assert.Equal(("1.0.0", "2.0.0"), (RecordIn(_old)!.Version, RecordIn(_new)!.Version));

        await Install(_new, "2.1.0");
        Assert.Equal(("1.0.0", "2.1.0"), (RecordIn(_old)!.Version, RecordIn(_new)!.Version));
        Assert.Equal("dll 1.0.0", Read(_old, Dll));
        Assert.Equal(2, _manifest.Load().Mods.Count);

        // The shipped configs of the version the other install is on are still there to compare with.
        Assert.NotNull(Shipped(_old));

        await Service().UninstallAsync(_new, RecordIn(_new)!, ConfigAction.Delete);
        Assert.Null(RecordIn(_new));
        Assert.False(File.Exists(Full(_new, Dll)));
        Assert.Equal("dll 1.0.0", Read(_old, Dll));
        Assert.NotNull(Shipped(_old));

        var (folder, _) = RemovedMods.LatestUndoable(_new)!.Value;
        Assert.True(Service().UndoRemoval(_new, folder).Ran);
        Assert.Equal(("1.0.0", "2.1.0"), (RecordIn(_old)!.Version, RecordIn(_new)!.Version));

        await Service().UninstallAsync(_new, RecordIn(_new)!, ConfigAction.Delete);
        await Service().UninstallAsync(_old, RecordIn(_old)!, ConfigAction.Delete);
        Assert.Empty(_manifest.Load().Mods);
        Assert.False(Directory.Exists(Path.Combine(_baselines.Root, _target.Id.ToString())));
    }

    // An update held for Go back keeps its shipped configs, whatever the other install does meanwhile.
    [Fact]
    public async Task Going_back_finds_its_shipped_configs_after_the_other_install_updated()
    {
        await Install(_old, "1.0.0");
        await Install(_old, "1.1.0");
        await Install(_new, "2.0.0");
        await Install(_new, "2.1.0");

        var (folder, _) = RemovedMods.LatestReplaced(_old, _target.Id, false, "1.1.0")!.Value;
        Service().RevertUpdate(_old, RecordIn(_old)!, folder);

        Assert.Equal("1.0.0", RecordIn(_old)!.Version);
        Assert.NotNull(Shipped(_old));
    }

    // Copies made before 1.5.0 name no install.
    [Fact]
    public async Task Shipped_configs_from_before_are_still_compared_with()
    {
        await Install(_old, "1.0.0");
        var folder = Path.Combine(_baselines.Root, _target.Id.ToString());
        Directory.Move(Directory.GetDirectories(folder).Single(), Path.Combine(folder, "1.0.0"));
        Write(_old, Cfg, "{\"v\":\"1.0.0\",\"mine\":7}");

        await Install(_new, "2.0.0");
        await Install(_old, "1.1.0");

        Assert.Contains("1.1.0", Read(_old, Cfg));
        Assert.Contains("7", Read(_old, Cfg));
    }

    // One version, a file for each SPT: an update in one install is compared with what that install's file shipped.
    [Fact]
    public async Task Each_installs_config_is_compared_with_its_own_builds()
    {
        await Install(_old, "1.0.0", 41);
        await Install(_new, "1.0.0", 50);
        Write(_old, Cfg, "{\"v\":\"1.0.041\",\"mine\":7}");

        await Install(_old, "1.1.0", 42);

        Assert.Contains("1.1.042", Read(_old, Cfg)); // the default moved on
        Assert.Contains("7", Read(_old, Cfg)); // and the user's edit came along
        Assert.NotNull(Shipped(_new));
    }

    [Fact]
    public async Task Going_back_a_version_leaves_the_other_installs_record()
    {
        await Install(_old, "1.0.0");
        await Install(_new, "2.0.0");
        await Install(_new, "2.1.0");

        var (folder, _) = RemovedMods.LatestReplaced(_new, _target.Id, false, "2.1.0")!.Value;
        Service().RevertUpdate(_new, RecordIn(_new)!, folder);

        Assert.Equal(("1.0.0", "2.0.0"), (RecordIn(_old)!.Version, RecordIn(_new)!.Version));
    }

    [Fact]
    public async Task A_version_set_by_hand_is_the_installs_own()
    {
        await Install(_old, "1.0.0");

        _manifest.SetManualVersion(_target.Id, null, "Mod", "2.0.0", null, ["Mod"], installPath: _new);
        Assert.Equal(("1.0.0", "2.0.0"), (RecordIn(_old)!.Version, RecordIn(_new)!.Version));
        Assert.True(RecordIn(_old)!.IsAppManaged);

        _manifest.ClearManualVersion(_target.Id, installPath: _new);
        Assert.Null(RecordIn(_new));
        Assert.Equal("1.0.0", RecordIn(_old)!.Version);
    }

    [Fact]
    public async Task Records_that_name_no_install_are_named_before_switching_away()
    {
        await Install(_old, "1.0.0");
        var manifest = _manifest.Load();
        manifest.Mods[0].InstallPath = null;
        manifest.Mods.Add(new InstalledModRecord
        {
            ModId = 1, Name = "Elsewhere", Version = "1.0.0", InstalledAt = DateTimeOffset.UtcNow, Files = ["BepInEx/plugins/Other/other.dll"],
        });
        // A version set by hand before 1.5.0: no install, no files, just the folder.
        Write(_old, "BepInEx/plugins/ByHand/byhand.dll", "x");
        manifest.Mods.Add(new InstalledModRecord
        {
            ModId = 2, Name = "By hand", Version = "3.0.0", InstalledAt = DateTimeOffset.UtcNow, IsAppManaged = false, Folders = ["ByHand"],
        });

        // One that is switched off.
        Write(_old, "BepInEx/plugins.disabled/Off/off.dll", "x");
        manifest.Mods.Add(new InstalledModRecord
        {
            ModId = 3, Name = "Off", Version = "4.0.0", InstalledAt = DateTimeOffset.UtcNow, IsAppManaged = true,
            Files = ["BepInEx/plugins/Off/off.dll"],
        });
        _manifest.Save(manifest);

        Assert.NotNull(RecordIn(_new)); // what would go wrong without it
        Assert.Equal(3, _manifest.NameUnstamped(_old));
        Assert.Null(_manifest.Load().FindFor(_new, 2, false));
        Assert.Null(_manifest.Load().FindFor(_new, 3, false));

        Assert.Null(RecordIn(_new));
        Assert.Equal("1.0.0", RecordIn(_old)!.Version);
        Assert.NotNull(_manifest.Load().FindFor(_new, 1, false));
    }

    [Fact]
    public void A_saved_download_waits_for_the_install_it_was_saved_for()
    {
        var ledger = new DownloadLedgerService(Path.Combine(_root, "downloads.json"));
        DownloadedModRecord Saved(string version, string? install) => new()
        {
            ModId = 5, Name = "Mod", Version = version, DownloadedAt = DateTimeOffset.UtcNow, ArchivePath = "x.zip",
            InstallPath = install is null ? null : InstallStamp.Of(install),
        };

        ledger.Record(Saved("1.0.0", null)); // from before 1.5.0
        ledger.Record(Saved("1.0.0", _old));
        ledger.Record(Saved("1.0.0", _new));
        Assert.Equal(2, ledger.Load().Downloads.Count);

        Assert.True(ledger.SetState(5, false, "1.0.0", DownloadState.Confirmed, _new));
        Assert.Empty(ledger.Pending(_new));
        Assert.Single(ledger.Pending(_old));
        Assert.Equal(DownloadState.Pending, ledger.Find(5, false, _old)!.State);

        // Its folder gone, what was saved for it is offered where the mod is, and settled there.
        Directory.Delete(_old, recursive: true);
        Assert.Single(ledger.Pending(_new));
        Assert.True(ledger.SetState(5, false, "1.0.0", DownloadState.Confirmed, _new));
        Assert.Empty(ledger.Pending(_new));
    }

    private void SetByHandBefore150(string? stamp = null)
    {
        var manifest = _manifest.Load();
        manifest.Mods.Add(new InstalledModRecord
        {
            ModId = 2, Name = "By hand", Version = "3.0.0", InstalledAt = DateTimeOffset.UtcNow, IsAppManaged = false, Folders = ["ByHand"], InstallPath = stamp,
        });
        _manifest.Save(manifest);
    }

    [Fact]
    public void A_version_set_by_hand_goes_on_applying_in_both_installs_that_have_the_mod()
    {
        Write(_old, "BepInEx/plugins/ByHand/byhand.dll", "x");
        Write(_new, "BepInEx/plugins/ByHand/byhand.dll", "x");
        SetByHandBefore150();

        Assert.Equal(2, _manifest.NameUnstamped(_old, _new));
        _manifest.SetManualVersion(2, null, "By hand", "4.0.0", null, ["ByHand"], installPath: _new);

        Assert.Equal("3.0.0", _manifest.Load().FindFor(_old, 2, false)!.Version);
        Assert.Equal("4.0.0", _manifest.Load().FindFor(_new, 2, false)!.Version);
    }

    [Fact]
    public void A_version_set_by_hand_follows_a_folder_that_was_moved()
    {
        Write(_new, "BepInEx/plugins/ByHand/byhand.dll", "x");
        var gone = Path.Combine(_root, "renamed-since");
        SetByHandBefore150(InstallStamp.Of(gone));

        Assert.Equal(0, _manifest.AdoptMoved(_new, _baselines)); // only a name to go by
        Assert.Equal(1, _manifest.AdoptMoved(_new, _baselines, left: gone));
        Assert.Equal("3.0.0", _manifest.Load().FindFor(_new, 2, false)!.Version);
    }

    [Fact]
    public async Task A_renamed_SPT_folder_keeps_its_records_and_config_edits()
    {
        await Install(_old, "1.0.0");
        File.WriteAllText(Full(_old, Cfg), """{"v":"1.0.0","mine":7}""");
        var renamed = Path.Combine(_root, "renamed");

        Assert.Equal(0, _manifest.AdoptMoved(_new, _baselines)); // another install, and the folder is there
        Directory.Move(_old, renamed);
        Assert.Equal(0, _manifest.AdoptMoved(_new, _baselines)); // gone, but the mod isn't in this one
        Assert.Equal(1, _manifest.AdoptMoved(renamed, _baselines));
        Assert.Equal(0, _manifest.AdoptMoved(renamed, _baselines));

        await Install(renamed, "2.0.0");
        Assert.Equal("2.0.0", _manifest.Load().Mods.Single(m => m.ModId == _target.Id).Version);
        Assert.Contains("\"mine\":7", Read(renamed, Cfg).Replace(" ", ""));
    }

    // As reported on 1.4.13: every update refused, the records naming the folder this one was copied from.
    [Fact]
    public async Task A_copied_SPT_folder_gets_its_own_records_and_the_first_keeps_its()
    {
        await Install(_old, "1.0.0");
        File.WriteAllText(Full(_old, Cfg), """{"v":"1.0.0","mine":7}""");
        Write(_new, Dll, Read(_old, Dll));
        Write(_new, Cfg, Read(_old, Cfg));

        Assert.Equal(1, _manifest.AdoptMoved(_new, _baselines));
        Assert.Equal(0, _manifest.AdoptMoved(_new, _baselines));
        await Install(_new, "2.0.0");

        Assert.Equal("2.0.0", RecordIn(_new)!.Version);
        Assert.Contains("\"mine\":7", Read(_new, Cfg).Replace(" ", ""));
        Assert.Equal("1.0.0", RecordIn(_old)!.Version);
        Assert.Equal("dll 1.0.0", Read(_old, Dll));
        Assert.NotNull(Shipped(_old));
    }

    private void CopyInstall()
    {
        foreach (var file in Directory.GetFiles(_old, "*", SearchOption.AllDirectories))
            Write(_new, Path.GetRelativePath(_old, file).Replace('\\', '/'), File.ReadAllText(file));
    }

    [Fact]
    public async Task A_file_a_mod_replaced_is_put_back_in_both_folders()
    {
        Write(_old, Dll, "the user's own");
        await Install(_old, "1.0.0");
        CopyInstall();
        Assert.Equal(1, _manifest.AdoptMoved(_new, _baselines));

        await Service().UninstallAsync(_new, RecordIn(_new)!, ConfigAction.Delete);
        await Service().UninstallAsync(_old, RecordIn(_old)!, ConfigAction.Delete);

        Assert.Equal("the user's own", Read(_new, Dll));
        Assert.Equal("the user's own", Read(_old, Dll));
    }

    // It shares a file with its mod, which stays when it is unsubscribed.
    [Fact]
    public async Task An_addon_unsubscribed_in_a_copied_folder_does_not_come_back()
    {
        const string shared = "BepInEx/plugins/Mod/text.txt", own = "BepInEx/plugins/Mod/extra.txt";
        await Install(_old, "1.0.0");
        Write(_old, shared, "text");
        Write(_old, own, "extra");
        var manifest = _manifest.Load();
        manifest.Mods[0].Files.Add(shared);
        FileFingerprint Print(string file) => FileFingerprint.Compute(Full(_old, file), file)!;
        manifest.Mods.Add(new InstalledModRecord
        {
            ModId = 9, IsAddon = true, Name = "Texts", Version = "1.0.0", InstalledAt = DateTimeOffset.UtcNow, IsAppManaged = true,
            InstallPath = InstallStamp.Of(_old), Files = [shared, own], Fingerprints = [Print(shared), Print(own)],
        });
        _manifest.Save(manifest);
        CopyInstall();
        Assert.Equal(2, _manifest.AdoptMoved(_new, _baselines));

        await Service().UninstallAsync(_new, _manifest.Load().FindFor(_new, 9, true)!, ConfigAction.Delete);
        Assert.True(File.Exists(Full(_new, shared)));
        Assert.Equal(0, _manifest.AdoptMoved(_new, _baselines));

        // Nor from one file that is the same in a version put in by hand.
        Write(_new, own, "another version's");
        Assert.Equal(0, _manifest.AdoptMoved(_new, _baselines));
    }

    [Fact]
    public async Task Another_copy_of_a_mod_is_not_taken_for_the_one_that_was_moved()
    {
        await Install(_old, "1.0.0");
        Write(_new, Dll, "another version, put in by hand");
        Assert.Equal(0, _manifest.AdoptMoved(_new, _baselines));
        Directory.Move(_old, Path.Combine(_root, "renamed"));

        Assert.Equal(0, _manifest.AdoptMoved(_new, _baselines));
        Assert.Null(RecordIn(_new));
    }

    // The other install's copies are from before 1.5.0, so they name no install.
    [Fact]
    public async Task Undo_does_not_leave_a_mod_compared_with_the_other_installs_configs()
    {
        await Install(_old, "1.0.0", 41);
        var folder = Path.Combine(_baselines.Root, _target.Id.ToString());
        Directory.Move(Directory.GetDirectories(folder).Single(), Path.Combine(folder, "1.0.0"));
        await Install(_new, "1.0.0", 50);

        await Service().UninstallAsync(_new, RecordIn(_new)!, ConfigAction.Delete);
        Service().UndoRemoval(_new, RemovedMods.LatestUndoable(_new)!.Value.Folder);

        Assert.Contains("1.0.050", File.ReadAllText(Shipped(_new)!));
    }
}
