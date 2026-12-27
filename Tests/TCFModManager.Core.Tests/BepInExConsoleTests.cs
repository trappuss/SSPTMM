using System.Text;
using TCFModManager.Core.Services;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork (1.5.3): hiding BepInEx's console, which SPT 5.0 ships switched on.
public sealed class BepInExConsoleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ssptmm-console-" + Guid.NewGuid().ToString("N"));

    private string Config => Path.Combine(_root, "BepInEx", "config", "BepInEx.cfg");

    public BepInExConsoleTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
        File.WriteAllText(Path.Combine(_root, "EscapeFromTarkov.exe"), "");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Only_the_consoles_own_line_changes(string newline)
    {
        // [Logging.Disk] has an Enabled of its own: the log Diagnose logs reads.
        var before = string.Join(newline,
            "[Logging.Console]", "", "## Enables showing a console for log output.", "# Default value: true", "Enabled = true", "",
            "PreventClose = false", "", "[Logging.Disk]", "", "Enabled = true", "");
        File.WriteAllText(Config, before, new UTF8Encoding(false));
        Assert.True(BepInExConsole.IsShown(_root));

        Assert.Null(BepInExConsole.SetShown(_root, false));

        Assert.False(BepInExConsole.IsShown(_root));
        var at = before.IndexOf("Enabled = true", StringComparison.Ordinal);
        Assert.Equal(before[..at] + "Enabled = false" + before[(at + "Enabled = true".Length)..], File.ReadAllText(Config));

        Assert.Null(BepInExConsole.SetShown(_root, true));
        Assert.Equal(Encoding.UTF8.GetBytes(before), File.ReadAllBytes(Config));
    }

    [Fact]
    public void A_config_without_it_is_left_alone()
    {
        Assert.Null(BepInExConsole.IsShown(_root));
        Assert.NotNull(BepInExConsole.SetShown(_root, false));
        Assert.False(File.Exists(Config));

        File.WriteAllText(Config, "[Logging.Disk]\nEnabled = true\n");
        Assert.Null(BepInExConsole.IsShown(_root));
        Assert.NotNull(BepInExConsole.SetShown(_root, false));
        Assert.Equal("[Logging.Disk]\nEnabled = true\n", File.ReadAllText(Config));
    }
}
