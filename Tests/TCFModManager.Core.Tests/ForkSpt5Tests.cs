using TCFModManager.Core.Models;
using TCFModManager.Core.ServerMap;
using TCFModManager.Core.Services;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork (1.5.0): SPT 5.0's own install.
public sealed class ForkSpt5Tests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spt5-" + Guid.NewGuid().ToString("N"));

    public ForkSpt5Tests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // ---- SPT 5.0's install ----

    [Fact]
    public void SPTs_own_files_are_not_mods()
    {
        foreach (var path in new[]
        {
            "BepInEx/plugins/sptushonka/SPTushonka.Core.dll", "BepInEx/patchers/sptushonka-prepatch.dll", "BepInEx/plugins/Real/Real.dll",
        })
        {
            var full = Path.Combine(_root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "x");
        }

        Assert.Equal(["Real"], InstalledModScanner.Scan(_root).Select(m => m.Name));
        Assert.True(InstalledModScanner.IsNeverReported("sptushonka"));
        Assert.True(InstalledModScanner.IsNeverReported("sptushonka-prepatch"));
    }

    [Fact]
    public void SPTs_own_files_are_not_switched_off()
    {
        var folder = Path.Combine(_root, "BepInEx", "plugins", "sptushonka");
        Directory.CreateDirectory(folder);

        var outcome = ModDisableService.Apply(
            [new InstalledMod { Name = "sptushonka", Target = InstalledModTarget.Client, FolderPath = folder }], disable: true, _root);

        Assert.Empty(outcome.Moved);
        Assert.Single(outcome.Failed);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public void Server_mods_for_another_SPT_are_found()
    {
        Directory.CreateDirectory(Path.Combine(_root, "SPT_Runtime"));
        File.WriteAllText(Path.Combine(_root, "SPT_Runtime", "SPT.Server.exe"), "server");

        InstalledMod Mod(string name, string? spt, bool off = false, InstalledModTarget target = InstalledModTarget.Server, string server = "SPT_Runtime") =>
            new() { Name = name, Target = target, FolderPath = Path.Combine(_root, server, "user", "mods", name), SptVersion = spt, IsDisabled = off };

        var mods = new[]
        {
            Mod("old", "~4.1.0"), Mod("exact", "5.0.0"), Mod("right", "~5.0.0"), Mod("both", "~4.1.0 || ~5.0.0"),
            Mod("two numbers", "5.0"), Mod("two numbers, =", "=5.0.x"), Mod("two numbers, parts", "4.1 || 5.0"),
            Mod("off", "~4.1.0", off: true), Mod("blank", null), Mod("client", "~4.1.0", target: InstalledModTarget.Client),
            Mod("left by 4.0", "~4.0.0", server: "SPT"), // a folder this server never reads
        };

        Assert.Equal(["old"], InstalledModScanner.ForAnotherSpt(mods, _root, "5.0.0").Select(m => m.Name));
        Assert.Equal(["old", "exact"], InstalledModScanner.ForAnotherSpt(mods, _root, "5.0.1").Select(m => m.Name));
        Assert.Empty(InstalledModScanner.ForAnotherSpt(mods, _root, null));
    }

    // An exe whose file version is 5 or more: the .NET runtime's own core library, under SPT's name.
    [Fact]
    public void There_is_no_Server_Map_mod_for_5()
    {
        var server = Path.Combine(_root, "SPT_Runtime");
        Directory.CreateDirectory(server);
        File.Copy(typeof(object).Assembly.Location, Path.Combine(server, "SPT.Server.exe"));

        var installed = new InstalledServerMapMod { PayloadPath = "p", StubLine = ServerMapSptLine.Spt41 };
        Assert.Equal(ServerMapSptLine.None, ServerMapModVersions.LineFor(installed, _root));
        Assert.Equal("", ServerMapAddon.PageUrl(ServerMapSptLine.None));
        Assert.Equal("", ServerMapAddon.AddonId(ServerMapSptLine.None));
    }

    [Theory]
    [InlineData("5.0.0", true)]
    [InlineData("4.1.7", false)]
    [InlineData(null, false)]
    public void Five_is_experimental(string? version, bool expected) =>
        Assert.Equal(expected, SptInstallationService.IsExperimental(version));
}
