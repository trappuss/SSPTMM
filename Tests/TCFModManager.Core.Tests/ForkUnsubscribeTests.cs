using System.Net;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;
using Xunit;

namespace TCFModManager.Core.Tests;

//
// Fork (1.4.12): an unsubscribe takes what the mod left in its own folders (ModInstallService
// TakeLeftovers), and the update of a mod that is switched off switches off what the new version
// adds (ModDisableService.NewFoldersToSwitchOff). Asserted on the disk, as ResilienceRemovalTests are.
//
public class ForkUnsubscribeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tcfmm-unsub-" + Guid.NewGuid().ToString("N"));
    private readonly string _install;
    private readonly ModInstallManifestService _manifest;

    private static int _nextId = 2_900_000 + Random.Shared.Next(0, 10_000) * 10;
    private readonly List<int> _ids = [];

    public ForkUnsubscribeTests()
    {
        _install = Path.Combine(_root, "install");
        Write("EscapeFromTarkov.exe", "game");
        Write("SPT/SPT.Server.exe", "server");
        _manifest = new ModInstallManifestService(Path.Combine(_root, "installed-mods.json"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }

        foreach (var id in _ids)
        {
            var kept = Path.Combine(AppPaths.DataDirectory, ModInstallService.OverwrittenDirectoryName, id.ToString());
            try { if (Directory.Exists(kept)) Directory.Delete(kept, recursive: true); }
            catch (IOException) { }
        }
    }

    private string Full(string relative) => Path.Combine(_install, relative.Replace('/', Path.DirectorySeparatorChar));

    private string Write(string relative, string content)
    {
        var full = Full(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    private InstallTarget NewTarget()
    {
        var id = Interlocked.Add(ref _nextId, 1);
        _ids.Add(id);
        return new InstallTarget(id, false, $"Test {id}", null, null, null);
    }

    private sealed class ArchiveHandler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    private ModInstallService Service(byte[]? archive = null) => new(
        new ModDownloadService(new HttpClient(new ArchiveHandler(archive ?? []))),
        _manifest,
        removedMods: new RemovedMods(() => RemovedModsRetention.UntilCleared));

    private Task<ModInstallResult> Install(InstallTarget target, params (string Path, string Content)[] files) =>
        Service(ArchiveFileTests.Zip(files))
            .InstallAsync(target, new ModVersion { Id = 1, Version = "1.0.0", Link = "https://example.test/a" }, _install);

    private InstalledModRecord RecordOf(InstallTarget target) => _manifest.Load().Find(target.Id, target.IsAddon)!;

    private static string Held(string folder, string relative) =>
        Path.Combine(folder, RemovedMods.FilesFolder, relative.Replace('/', Path.DirectorySeparatorChar));

    // --- Unsubscribe once ----------------------------------------------------------------------

    [Fact]
    public async Task What_the_mod_wrote_in_its_folder_goes_with_it()
    {
        var target = NewTarget();
        await Install(target, ("user/mods/Cola/cola.dll", "the mod"));
        Write("SPT/user/mods/Cola/logs/run.log", "written by the mod");

        var result = await Service().UninstallAsync(_install, RecordOf(target), ConfigAction.Delete, takeLeftovers: true);

        Assert.False(Directory.Exists(Full("SPT/user/mods/Cola")));
        Assert.Empty(result.FoldersLeft);
        Assert.Equal("written by the mod", File.ReadAllText(Held(result.HoldingFolder!, "SPT/user/mods/Cola/logs/run.log")));
    }

    [Fact]
    public async Task Without_asking_the_folder_stays_as_before()
    {
        var target = NewTarget();
        await Install(target, ("user/mods/Cola/cola.dll", "the mod"));
        Write("SPT/user/mods/Cola/logs/run.log", "written by the mod");

        var result = await Service().UninstallAsync(_install, RecordOf(target), ConfigAction.Delete);

        Assert.True(File.Exists(Full("SPT/user/mods/Cola/logs/run.log")));
        Assert.Single(result.FoldersLeft);
    }

    [Fact]
    public async Task A_changed_file_goes_too_and_is_not_said_to_be_kept()
    {
        var target = NewTarget();
        await Install(target, ("user/mods/Cola/cola.dll", "the mod"), ("user/mods/Cola/notes.txt", "as shipped"));
        File.WriteAllText(Full("SPT/user/mods/Cola/notes.txt"), "edited");

        var result = await Service().UninstallAsync(_install, RecordOf(target), ConfigAction.Delete, takeLeftovers: true);

        Assert.False(Directory.Exists(Full("SPT/user/mods/Cola")));
        Assert.Empty(result.KeptChanged);
        Assert.Equal("edited", File.ReadAllText(Held(result.HoldingFolder!, "SPT/user/mods/Cola/notes.txt")));
    }

    [Fact]
    public async Task A_folder_another_record_has_files_in_stays()
    {
        var mod = NewTarget();
        var other = NewTarget();
        await Install(mod, ("user/mods/Shared/a.dll", "a"));
        await Install(other, ("user/mods/Shared/b.dll", "b"));
        Write("SPT/user/mods/Shared/cache.bin", "left");

        await Service().UninstallAsync(_install, RecordOf(mod), ConfigAction.Delete, takeLeftovers: true);

        Assert.False(File.Exists(Full("SPT/user/mods/Shared/a.dll")));
        Assert.Equal("b", File.ReadAllText(Full("SPT/user/mods/Shared/b.dll")));
        Assert.Equal("left", File.ReadAllText(Full("SPT/user/mods/Shared/cache.bin")));
    }

    [Fact]
    public async Task Undo_puts_what_was_left_back_too()
    {
        var target = NewTarget();
        await Install(target, ("user/mods/Cola/cola.dll", "the mod"));
        Write("SPT/user/mods/Cola/logs/run.log", "written by the mod");

        var result = await Service().UninstallAsync(_install, RecordOf(target), ConfigAction.Delete, takeLeftovers: true);
        var undo = Service().UndoRemoval(_install, result.HoldingFolder!);

        Assert.True(undo.Ran);
        Assert.Empty(undo.Blocked);
        Assert.Equal("the mod", File.ReadAllText(Full("SPT/user/mods/Cola/cola.dll")));
        Assert.Equal("written by the mod", File.ReadAllText(Full("SPT/user/mods/Cola/logs/run.log")));
    }

    [Fact]
    public async Task Undo_puts_a_mod_that_was_off_back_off()
    {
        var target = NewTarget();
        await Install(target, ("user/mods/Cola/cola.dll", "the mod"));

        // As the Installed page removes one that was off: switched on first, and the removal told so.
        var result = await Service().UninstallAsync(_install, RecordOf(target), ConfigAction.Delete, takeLeftovers: true,
            wasOff: ["SPT/user/mods/Cola"]);
        var undo = Service().UndoRemoval(_install, result.HoldingFolder!);

        Assert.True(undo.Ran);
        Assert.False(Directory.Exists(Full("SPT/user/mods/Cola")));
        Assert.Equal("the mod", File.ReadAllText(Full("SPT/user/mods.disabled/Cola/cola.dll")));
    }

    // --- Updated while off ---------------------------------------------------------------------

    private static InstalledModRecord Record(params string[] files) => new()
    {
        ModId = 1,
        Name = "Cola",
        Version = "1.0.0",
        InstalledAt = DateTimeOffset.UnixEpoch,
        Files = [.. files],
    };

    [Fact]
    public void What_a_new_version_adds_goes_off_with_the_rest()
    {
        var before = Record("SPT/user/mods/Cola/cola.dll");
        var placed = Record("SPT/user/mods/Cola/cola.dll", "SPT/user/mods/ColaQuests/quests.json", "BepInEx/plugins/Cola/client.dll");

        var off = ModDisableService.NewFoldersToSwitchOff(before, placed, ["SPT/user/mods/Cola"], []);

        Assert.Equal(["SPT/user/mods/ColaQuests", "BepInEx/plugins/Cola"], off);
    }

    [Fact]
    public void Beside_a_half_that_was_on_it_stays_on()
    {
        var before = Record("SPT/user/mods/Cola/cola.dll", "BepInEx/plugins/ColaClient/client.dll");
        var placed = Record("SPT/user/mods/Cola/cola.dll", "SPT/user/mods/Cola2/more.dll",
            "BepInEx/plugins/ColaClient/client.dll", "BepInEx/plugins/ColaUi/ui.dll");

        var off = ModDisableService.NewFoldersToSwitchOff(before, placed, ["SPT/user/mods.disabled/Cola"], []);

        Assert.Equal(["SPT/user/mods/Cola2"], off);
    }

    [Fact]
    public void A_folder_another_record_has_files_in_stays_on()
    {
        var before = Record("SPT/user/mods/Cola/cola.dll");
        var placed = Record("SPT/user/mods/Cola/cola.dll", "SPT/user/mods/Shared/x.json");

        var off = ModDisableService.NewFoldersToSwitchOff(before, placed, ["SPT/user/mods/Cola"], ["SPT/user/mods/Shared/other.dll"]);

        Assert.Empty(off);
    }
}
