using TCFModManager.Core.Models;
using TCFModManager.Core.Services;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork: Diagnose logs. The lines are from a real SPT 4.1.6 install's logs (2026-10-03), shortened
// where marked "...", with the user's path replaced.
public sealed class ForkLogDiagnosisTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diagnose-" + Guid.NewGuid().ToString("N"));

    public ForkLogDiagnosisTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static readonly LogFileSet NoFiles = new(null, null, null, null, false);

    private static DiagnosedMod Server(string name, string? guid = null, string? folder = null) =>
        new(name, name, folder ?? Path.Combine("mods", name), InstalledModTarget.Server, guid);

    private static DiagnosedMod Client(string name) =>
        new(name, name, Path.Combine("plugins", name), InstalledModTarget.Client, null);

    private static readonly DiagnosedMod Casino = Server("Casino", "com.casino");
    private static readonly DiagnosedMod Svm = Server("[SVM] Server Value Modifier", "com.svm");
    private static readonly DiagnosedMod Interchange = Client("ManimalInterchange");
    private static readonly DiagnosedMod Icebreaker = Client("ManimalIcebreaker");
    private static readonly DiagnosedMod LootingBots = Client("LootingBots");
    private static readonly DiagnosedMod Orbit = Client("ORBIT");
    private static readonly DiagnosedMod Checkmarks = Client("AllQuestsCheckmarks");

    private static LogModLocator Mods(params DiagnosedMod[] extra) => LogModLocator.From(
    [
        (Casino, [], ["Roulette.Server", "Casino.Server"]),
        (Svm, [], ["ServerValueModifier"]),
        (Interchange, ["Manimal-InterchangeRework"], []),
        (Icebreaker, ["Manimal-Icebreaker"], []),
        (LootingBots, ["LootingBots"], []),
        (Orbit, ["com.chazut.orbit"], []),
        (Checkmarks, ["ZGFueDkx-AllQuestsCheckmarks"], []),
        .. extra.Select(m => (m, Enumerable.Empty<string>(), Enumerable.Empty<string>())),
    ]);

    private static List<LogEntry> ServerLog(params string[] lines) => LogEntries.Parse(LogKind.Server, "spt.log", lines);

    private static IReadOnlyList<LogFinding> Find(IReadOnlyList<LogEntry> server, LogModLocator? mods = null,
        IReadOnlyList<LogEntry>? bepInEx = null, IReadOnlyList<LogEntry>? game = null) =>
        LogDiagnoser.Diagnose(NoFiles, server, bepInEx ?? [], game ?? [], mods ?? Mods()).Findings;

    [Fact]
    public void Server_lines_split_into_entries_with_what_is_under_them()
    {
        var entries = ServerLog(
            "[2026-09-27 21:11:25.683][Error][SPTarkov.Server.Core.Controllers.ClientLogController] [SPT.Singleplayer] 2 plugins failed to load due to errors:",
            "Could not load [Manimal-InterchangeRework 1.0.5] because it has missing dependencies: com.arys.unitytoolkit (v2.0.2 or newer)",
            "Skipping [Manimal-Icebreaker 1.1.3] because it has a dependency that was not loaded. See previous errors for details.",
            "",
            "[2026-09-27 21:11:27.746][Information][SPTarkov.Server.Middleware.SptLoggerMiddleware] [Client Request] /client/checkVersion");

        Assert.Equal(2, entries.Count);
        Assert.Equal("Error", entries[0].Level);
        Assert.Equal("SPTarkov.Server.Core.Controllers.ClientLogController", entries[0].Source);
        Assert.Equal(2, entries[0].More.Count);
        Assert.Equal(new DateTime(2026, 9, 27, 21, 11, 25, 683), entries[0].At);
        Assert.Equal(5, entries[1].Line);
    }

    [Fact]
    public void Only_the_servers_last_run_is_read()
    {
        var entries = ServerLog(
            "[2026-10-03 01:45:05.594][Information][SPTarkov.Server.Modding.ModLoader] Applying enum prepatch definitions: X",
            "[2026-10-03 01:45:08.827][Information][SPTarkov.Server.Modding.ModValidator] ModLoader: loading: 63 server mods...",
            "[2026-10-03 01:50:00.000][Error][ServerValueModifier.SVM] [SVM] Initialization cancelled: Preset or/and Loader is not found or null",
            "[2026-10-03 02:16:20.000][Information][SPTarkov.Server.Modding.ModLoader] Applying enum prepatch definitions: X",
            "[2026-10-03 02:16:21.000][Information][SPTarkov.Server.Modding.ModValidator] ModLoader: loading: 63 server mods...");

        var run = LogDiagnoser.LastRun(entries);

        Assert.Equal(2, run.Count);
        Assert.StartsWith("Applying enum prepatch", run[0].Message);
        Assert.Empty(Find(run));
    }

    [Fact]
    public void Plugins_the_game_could_not_load_are_traced_to_their_mods()
    {
        var found = Find(ServerLog(
            "[2026-09-27 21:11:25.683][Error][SPTarkov.Server.Core.Controllers.ClientLogController] [SPT.Singleplayer] 2 plugins failed to load due to errors:",
            "Could not load [Manimal-InterchangeRework 1.0.5] because it has missing dependencies: com.arys.unitytoolkit (v2.0.2 or newer)",
            "Skipping [Manimal-Icebreaker 1.1.3] because it has a dependency that was not loaded. See previous errors for details.",
            "[2026-09-27 22:21:52.504][Error][SPTarkov.Server.Core.Controllers.ClientLogController] [SPT.Singleplayer] 1 plugin failed to load due to errors:",
            "Could not load [LootingBots 1.8.0] because it is incompatible with: com.chazut.orbit"));

        var missing = Assert.Single(found, f => f.Kind == LogFindingKind.PluginMissingDependency);
        Assert.Same(Interchange, missing.Mod);
        Assert.Equal(["Manimal-InterchangeRework 1.0.5", "com.arys.unitytoolkit (v2.0.2 or newer)"], missing.Args);

        Assert.Same(Icebreaker, Assert.Single(found, f => f.Kind == LogFindingKind.PluginDependencyNotLoaded).Mod);

        var clash = Assert.Single(found, f => f.Kind == LogFindingKind.PluginIncompatible);
        Assert.Same(LootingBots, clash.Mod);
        Assert.Same(Orbit, Assert.Single(clash.Others));
    }

    // Fork (1.5.0): BepInEx 6's wording, from BaseChainloader.cs.
    [Theory]
    [InlineData("it has missing dependencies: com.arys.unitytoolkit (>=2.0.2), com.b. Install the listed plugin(s) and restart the game.",
        "com.arys.unitytoolkit (>=2.0.2), com.b")]
    [InlineData("the following dependencies are installed with an incompatible version: com.arys.unitytoolkit (found 1.0.0, requires >=2.0.2). Update the listed plugin(s) to a version that satisfies the requirement.",
        "com.arys.unitytoolkit (found 1.0.0, requires >=2.0.2)")]
    public void Spt5s_missing_dependency_lines_are_read(string why, string what)
    {
        var found = Find(ServerLog(
            "[2026-09-27 21:11:25.683][Error][SPTarkov.Server.Core.Controllers.ClientLogController] [SPT.Singleplayer] 1 plugin failed to load due to errors:",
            "Could not load [Manimal-InterchangeRework 1.0.5] because " + why));

        var missing = Assert.Single(found, f => f.Kind == LogFindingKind.PluginMissingDependency);
        Assert.Same(Interchange, missing.Mod);
        Assert.Equal(["Manimal-InterchangeRework 1.0.5", what], missing.Args);
    }

    [Fact]
    public void A_failed_request_is_traced_to_the_mod_in_its_stack()
    {
        var found = Find(ServerLog(
            "[2026-09-29 04:17:15.327][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware] Error handling request: /roulette/state",
            "[2026-09-29 04:17:15.327][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware] Object reference not set to an instance of an object.",
            "[2026-09-29 04:17:15.332][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware]    at SPTarkov.Server.Core.Routers.EventOutputHolder.ResetOutput(MongoId sessionId)",
            "   at SPTarkov.Server.Core.Routers.EventOutputHolder.GetOutput(MongoId sessionId)",
            @"   at Roulette.Server.RouletteCallbacks.Output(MongoId sessionId) in H:\SPTMods\SPT-Casino\src\Roulette.Server\RouletteCallbacks.cs:line 93",
            "[2026-09-29 04:17:16.000][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware] Error handling request: /roulette/state",
            "[2026-09-29 04:17:16.000][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware] Object reference not set to an instance of an object.",
            "[2026-09-29 04:17:16.000][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware]    at SPTarkov.Server.Core.Routers.EventOutputHolder.ResetOutput(MongoId sessionId)",
            "   at Roulette.Server.RouletteCallbacks.State(StateRequest info, MongoId sessionId)"));

        var failed = Assert.Single(found);
        Assert.Equal(LogFindingKind.RequestFailed, failed.Kind);
        Assert.Same(Casino, failed.Mod);
        Assert.Equal(["/roulette/state", "Object reference not set to an instance of an object."], failed.Args);
        Assert.Equal(2, failed.Count);
        Assert.Equal(
            "Error handling request: /roulette/state\nObject reference not set to an instance of an object.\n"
            + @"at Roulette.Server.RouletteCallbacks.Output(MongoId sessionId) in H:\SPTMods\SPT-Casino\src\Roulette.Server\RouletteCallbacks.cs:line 93",
            failed.Quote);
    }

    // Fork (1.4.7): seen on a 4.1.6 server whose mod threw while loading (2026-11-11).
    [Fact]
    public void The_server_giving_up_is_said_with_its_error_and_the_mod_whose_code_threw()
    {
        var found = Find(ServerLog(
            "[2026-11-12 00:41:57.000][Critical][SPTarkov.Server.Core] The server has unexpectedly stopped, reach out to the support channel in our Discord server. Include a screenshot of this message and the surrounding error(s) above and below",
            "Roulette is broken on purpose: turn it off to start the server.",
            "   at Roulette.Server.BrokenOnPurpose.OnLoadAsync(CancellationToken cancellationToken)",
            "   at SPTarkov.Server.Extensions.ProgramExtensions.RunPreSptLoadCallbacks(IServiceProvider serviceProvider, ILogger logger, CancellationToken cancellationToken)"));

        var stopped = Assert.Single(found);
        Assert.Equal(LogFindingKind.ServerStopped, stopped.Kind);
        Assert.Equal(LogSeverity.Critical, stopped.Severity);
        Assert.Same(Casino, stopped.Mod);
        Assert.Equal(["Roulette is broken on purpose: turn it off to start the server."], stopped.Args);
    }

    [Fact]
    public void Raid_results_the_server_could_not_read_are_said_with_the_type()
    {
        var found = Find(ServerLog(
            "[2026-10-02 10:00:00.000][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware] Error handling request: /client/match/local/end",
            "[2026-10-02 10:00:00.000][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware] The JSON value could not be converted to SPTarkov.Server.Core.Models.Enums.SkillTypes. Path: $[52].Id | LineNumber: 0 | BytePositionInLine: 4513.",
            "[2026-10-02 10:00:00.000][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware]    at System.Text.Json.ThrowHelper.ThrowJsonException(String message)"));

        var lost = Assert.Single(found);
        Assert.Equal(LogFindingKind.RaidResultsLost, lost.Kind);
        Assert.Equal(LogSeverity.Critical, lost.Severity);
        Assert.Equal(["SkillTypes"], lost.Args);
    }

    [Fact]
    public void Profiles_clothing_and_the_port_are_said_without_a_mod()
    {
        var found = Find(ServerLog(
            "[2026-09-27 15:51:01.942][Critical][SPTarkov.Server.Core.Services.Profile.ProfileMigrationService] SPTarkov.Server.Core.Exceptions.Items.InvalidModdedClothingException: Clothing item: CustomisationStorage { Id = 6ab93267b208402e592581f6, Source = unlockedInGame, Type = suite } found in profile that does not exist in SPT. You WILL experience errors...",
            "[2026-09-27 15:51:01.943][Critical][SPTarkov.Server.Core.Services.Profile.ProfileMigrationService] Failed to load profile with ID '6ab93267b208402e592581aa'. The profile will be marked as invalid.",
            "[2026-09-27 15:52:00.000][Critical][SPTarkov.Server.Core] Failed to start the web server on 127.0.0.1:6969. Socket error: AddressAlreadyInUse (10048)."));

        Assert.Equal(
            [LogFindingKind.ProfileInvalid, LogFindingKind.PortInUse, LogFindingKind.ProfileClothingMissing],
            found.Select(f => f.Kind));
        Assert.All(found, f => Assert.Null(f.Mod));
        Assert.Equal(["127.0.0.1:6969"], found[1].Args);
    }

    [Fact]
    public void Items_and_traders_from_a_removed_mod_are_said_with_their_ids()
    {
        // SPT 4.1.6's lines for a profile holding a removed mod's item, and one that dealt with a
        // removed mod's trader (fixer-mod_item_found, fixer-trader_found).
        var found = Find(ServerLog(
            "[2026-10-07 20:00:00.000][Critical][SPTarkov.Server.Core.Services.Profile.ProfileMigrationService] Failed to load profile with ID '6ac065b3a2a7936f346528aa'. The profile will be marked as invalid.",
            "[2026-10-07 20:00:00.001][Critical][SPTarkov.Server.Core.Services.Profile.ProfileMigrationService] SPTarkov.Server.Core.Exceptions.Items.InvalidModdedItemException: Item: 6ac08b5ba2a7936f34652936 found in profile that does not exist in items db. You WILL experience errors...",
            "[2026-10-07 20:00:00.002][Critical][SPTarkov.Server.Core.Services.Profile.ProfileMigrationService] SPTarkov.Server.Core.Exceptions.Items.InvalidModdedTraderException: Trader: 699f89c757994beece5cf7e1 found in profile but does not exist in SPT. You WILL experience errors..."));

        Assert.Equal(
            [LogFindingKind.ProfileInvalid, LogFindingKind.ProfileItemMissing, LogFindingKind.ProfileTraderMissing],
            found.Select(f => f.Kind).OrderBy(k => k));
        Assert.All(found, f => Assert.Null(f.Mod));
        Assert.Equal(["6ac08b5ba2a7936f34652936"], found.Single(f => f.Kind == LogFindingKind.ProfileItemMissing).Args);
        Assert.Equal(["699f89c757994beece5cf7e1"], found.Single(f => f.Kind == LogFindingKind.ProfileTraderMissing).Args);
    }

    [Fact]
    public void A_mods_own_error_and_a_relayed_plugin_error_name_the_mod()
    {
        var found = Find(ServerLog(
            "[2026-10-03 03:00:00.000][Error][ServerValueModifier.SVM] [SVM] Initialization cancelled: Preset or/and Loader is not found or null",
            "[2026-09-27 22:21:52.506][Error][SPTarkov.Server.Core.Controllers.ClientLogController] [ZGFueDkx-AllQuestsCheckmarks] Something broke"));

        Assert.Equal(2, found.Count);
        Assert.Same(Svm, found[0].Mod);
        Assert.Equal(["Initialization cancelled: Preset or/and Loader is not found or null"], found[0].Args);
        Assert.Same(Checkmarks, found[1].Mod);
    }

    [Fact]
    public void A_server_mod_missing_from_the_loaded_list_is_said_unless_it_came_after_the_run()
    {
        var later = Server("NewMod", "com.new") with { InstalledAt = new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 10, 3))) };
        var found = Find(ServerLog(
            "[2026-10-03 01:45:08.827][Information][SPTarkov.Server.Modding.ModValidator] ModLoader: loading: 2 server mods...",
            "[2026-10-03 01:45:09.257][Information][SPTarkov.Server.Modding.ModValidator] Mod: Casino version: 1.3.3 (GUID: com.casino | targets SPT: ~4.1.0) by: someone loaded"),
            Mods(later));

        Assert.Same(Svm, Assert.Single(found, f => f.Kind == LogFindingKind.ServerModNotLoaded).Mod);
    }

    [Fact]
    public void Two_mods_shipping_the_same_bundle_are_both_named()
    {
        foreach (var name in new[] { "SPTBetterRearSights", "WTT-ContentBackport" })
        {
            var bundle = Path.Combine(_dir, name, "bundles", "assets", "content", "items", "mods", "barrels");
            Directory.CreateDirectory(bundle);
            File.WriteAllText(Path.Combine(bundle, "barrel_vpo215_600mm_366tkm.bundle"), "x");
        }

        var a = Server("SPTBetterRearSights", folder: Path.Combine(_dir, "SPTBetterRearSights"));
        var b = Server("WTT-ContentBackport", folder: Path.Combine(_dir, "WTT-ContentBackport"));

        var found = Find(ServerLog(
            "[2026-10-03 05:21:06.980][Error][SPTarkov.Server.Core.Loaders.BundleLoader] Unable to add bundle: assets/content/items/mods/barrels/barrel_vpo215_600mm_366tkm.bundle"),
            Mods(a, b));

        var clash = Assert.Single(found);
        Assert.Equal(LogFindingKind.BundleClash, clash.Kind);
        Assert.Equal([a, b], new[] { clash.Mod! }.Concat(clash.Others));
    }

    [Fact]
    public void BepInEx_and_game_logs_are_read_too()
    {
        var bepInEx = LogEntries.Parse(LogKind.BepInEx, "LogOutput.log",
        [
            "[Message:   BepInEx] BepInEx 5.4.23.5 - EscapeFromTarkov (9/25/2026 5:56:49 PM)",
            "[Error  :ZGFueDkx-AllQuestsCheckmarks] Failed to set custom checkmark in ItemSpecificationPanel!",
            "[Error  :ZGFueDkx-AllQuestsCheckmarks] Failed to set custom checkmark in ItemSpecificationPanel!",
            "[Error  :   BepInEx] Could not load [LootingBots 1.8.0] because it is incompatible with: com.chazut.orbit",
        ]);
        var game = LogEntries.Parse(LogKind.GameErrors, "errors.log",
        [
            "2026-10-03 01:22:18.403 -04:00|0.16.9.5.40743|Error|assetBundle|Bundle \"mods/ak/Pic_Adapter_for_AK.bundle\" has dependency \"cab-1dc8d26be8722a766953ce9d8a444e8c\" that was not found in manifest ",
        ]);

        Assert.Equal("BepInEx", bepInEx[0].Source);
        Assert.Equal("Message", bepInEx[0].Level);

        var found = Find([], bepInEx: bepInEx, game: game);

        Assert.Same(LootingBots, Assert.Single(found, f => f.Kind == LogFindingKind.PluginIncompatible).Mod);
        var logged = Assert.Single(found, f => f.Kind == LogFindingKind.PluginLoggedErrors);
        Assert.Same(Checkmarks, logged.Mod);
        Assert.Equal(2, logged.Count);
        Assert.Equal(["mods/ak/Pic_Adapter_for_AK.bundle"], Assert.Single(found, f => f.Kind == LogFindingKind.BundleMissingDependency).Args);
    }

    // Fork (1.4.7): Fika.Core 2.4.6's own lines, as its source writes them.
    [Fact]
    public void What_fika_says_about_the_hosts_mods_and_server_is_read()
    {
        var bepInEx = LogEntries.Parse(LogKind.BepInEx, "LogOutput.log",
        [
            "[Error  :FikaModHandler] 2 forbidden mod(s) are loaded, have the server host allow or remove the following mods: com.chazut.orbit, com.unknown.thing",
            "[Error  :FikaModHandler] 1 missing required mod(s), verify the following mods are present: com.fika.headless",
            "[Warning:FikaModHandler] 1 mismatched mod(s) are loaded, verify the following mods are up to date with the server host: LootingBots",
            "[Error  : Fika.Core] FikaModHandler::VerifyMods: Response was invalid!",
            "[Error  : Fika.Core] Server version check failed. Expected: >2.4.1, received: 2.3.0",
        ]);

        var found = Find([], bepInEx: bepInEx);

        var forbidden = Assert.Single(found, f => f.Kind == LogFindingKind.FikaForbiddenMods);
        Assert.Equal(LogSeverity.Critical, forbidden.Severity);
        Assert.Same(Orbit, forbidden.Mod);
        Assert.Equal(["ORBIT, com.unknown.thing"], forbidden.Args); // by name where it is a mod here

        Assert.Equal(["com.fika.headless"], Assert.Single(found, f => f.Kind == LogFindingKind.FikaMissingMods).Args);

        var mismatch = Assert.Single(found, f => f.Kind == LogFindingKind.FikaMismatchedMods);
        Assert.Equal(LogSeverity.Warning, mismatch.Severity);
        Assert.Same(LootingBots, mismatch.Mod);

        Assert.Single(found, f => f.Kind == LogFindingKind.FikaNoServerMod);
        Assert.Equal(["2.4.1", "2.3.0"], Assert.Single(found, f => f.Kind == LogFindingKind.FikaServerVersion).Args);
        Assert.Equal(5, found.Count);
    }

    // Fork (1.4.8): the game's errors.log as a real install wrote it (2026-11-17), with Skills Extended
    // turned off and its skills still in a profile.
    [Fact]
    public void A_value_the_game_does_not_know_is_traced_to_the_mod_whose_prepatch_adds_it()
    {
        var game = LogEntries.Parse(LogKind.GameErrors, "errors.log",
        [
            "2026-11-17 06:40:07.084 -05:00|0.16.9.5.40743|Error|Default|JSON deserialization error: Cannot deserialize the current JSON object (e.g. {\"name\":\"value\"}) into type 'EFT.ProfileDescriptor[]' because the type requires a JSON array (e.g. [1,2,3]) to deserialize correctly.",
            "Path 'err', line 1, position 7..",
            "2026-11-17 06:40:07.096 -05:00|0.16.9.5.40743|Error|backend|JSON parsing error in response to https://127.0.0.1:6969/client/game/profile/list",
            "JSON parsing into EFT.ProfileDescriptor[] failed on response:",
            "Error details: Error converting value \"SignalsIntelligence\" to type 'EFT.ESkillId'. Path '[0].Skills.Common[45].Id', line 1, position 33908.",
            "2026-11-17 06:40:07.096 -05:00|0.16.9.5.40743|Error|Default|JSON parsing error in response to https://127.0.0.1:6969/client/game/profile/list: Error converting value \"SignalsIntelligence\" to type 'EFT.ESkillId'. Path '[0].Skills.Common[45].Id', line 1, position 33908.",
            "  Inner Exception 1: Requested value 'SignalsIntelligence' was not found.",
        ]);

        var skills = Server("SkillsExtended", "com.cj.skillsextended", Path.Combine("mods.disabled", "SkillsExtended"));

        var off = Assert.Single(Find([], Mods().WithAddedValue("SignalsIntelligence", skills, off: true), game: game));
        Assert.Equal(LogFindingKind.GameUnknownValue, off.Kind);
        Assert.Equal(LogSeverity.Critical, off.Severity);
        Assert.Same(skills, off.Mod);
        Assert.Equal(["/client/game/profile/list", "ESkillId", "SignalsIntelligence", "off"], off.Args);

        // The server half on and the game half not, and a value no prepatch here adds.
        Assert.Equal("on", Assert.Single(Find([], Mods().WithAddedValue("SignalsIntelligence", skills, off: false), game: game)).Args[3]);
        var nobody = Assert.Single(Find([], game: game));
        Assert.Null(nobody.Mod);
        Assert.Equal(string.Empty, nobody.Args[3]);
    }

    [Fact]
    public void Server_prepatches_are_read_from_every_mods_folder_and_a_broken_file_is_skipped()
    {
        var install = Path.Combine(Path.GetTempPath(), "ssptmm-prepatch-" + Guid.NewGuid().ToString("N"));
        try
        {
            var skills = Path.Combine(install, "SPT_Runtime", "user", "patchers", "com.cj.skillsextended");
            var broken = Path.Combine(install, "SPT_Runtime", "user", "patchers", "com.broken");
            Directory.CreateDirectory(skills);
            Directory.CreateDirectory(broken);
            Directory.CreateDirectory(Path.Combine(install, "SPT_Runtime", "user", "mods"));
            File.WriteAllText(Path.Combine(skills, "EnumExtensions.json"), "["
                + "{ \"enumType\": \"SPTarkov.Server.Core.Models.Enums.SkillTypes\", \"constantName\": \"Hacking\", \"constantValue\": 200 },"
                + "{ \"enumType\": \"SPTarkov.Server.Core.Models.Enums.SkillTypes\", \"constantName\": \"SignalsIntelligence\", \"constantValue\": 201 }"
                + "]");
            File.WriteAllText(Path.Combine(broken, "x.json"), "{ not json");

            Assert.Equal(
                [("com.cj.skillsextended", "Hacking"), ("com.cj.skillsextended", "SignalsIntelligence")],
                ServerPrepatches.Read(install));
            Assert.Empty(ServerPrepatches.Read(Path.Combine(install, "nothing-here")));
        }
        finally
        {
            Directory.Delete(install, recursive: true);
        }
    }

    [Fact]
    public void The_locator_takes_the_longest_namespace_and_names_nobody_for_a_shared_one()
    {
        var a = Server("A");
        var b = Server("B");
        var mods = LogModLocator.From(
        [
            (a, [], ["Shared.Lib", "Mod.A"]),
            (b, [], ["Shared.Lib", "Mod.A.Extra"]),
        ]);

        Assert.Same(a, mods.ByCode("Mod.A.Thing.Run"));
        Assert.Same(b, mods.ByCode("Mod.A.Extra.Thing.Run"));
        Assert.Null(mods.ByCode("Shared.Lib.Helper.Do"));
        Assert.Null(mods.ByCode("SPTarkov.Server.Core.Thing.Do"));
    }

    [Fact]
    public void Redacting_takes_out_the_user_ids_and_addresses_but_not_versions()
    {
        var text = string.Join("\n",
            @"Applying enum prepatch definitions: C:\Users\jdoe\SPT\user\patchers\x.json",
            "C:/Users/jdoe/AppData and jdoe said",
            "Failed to load profile with ID '6ab93267b208402e592581aa'. 6ab93267b208402e592581aa again",
            "client 192.168.1.20:25565 joined; server https://127.0.0.1:6969; plugin 1.8.0.0");

        var redacted = LogRedactor.Redact(text, @"C:\Users\jdoe", "jdoe");

        Assert.DoesNotContain("jdoe", redacted, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"%USERPROFILE%\SPT\user\patchers", redacted);
        Assert.Contains("%USERPROFILE%/AppData and <user> said", redacted);
        Assert.DoesNotContain("6ab93267b208402e592581aa", redacted);
        var id = System.Text.RegularExpressions.Regex.Matches(redacted, "id-[0-9a-f]{6}");
        Assert.Equal(2, id.Count);
        Assert.Equal(id[0].Value, id[1].Value);
        Assert.Contains("<ip>:25565", redacted);
        Assert.Contains("127.0.0.1:6969", redacted);
        Assert.Contains("1.8.0.0", redacted);
    }

    [Fact]
    public void The_files_are_found_where_SPT_4_1_puts_them()
    {
        var install = Path.Combine(_dir, "game");
        var logs = Path.Combine(install, "SPT_Runtime", "user", "logs");
        Directory.CreateDirectory(Path.Combine(logs, "spt"));
        Directory.CreateDirectory(Path.Combine(install, "SPT_Runtime", "SPT_Data"));
        File.WriteAllText(Path.Combine(install, "SPT_Runtime", "SPT.Server.exe"), "");
        File.WriteAllText(Path.Combine(logs, "spt", "spt20261002.log"), "old");
        File.SetLastWriteTimeUtc(Path.Combine(logs, "spt", "spt20261002.log"), new DateTime(2026, 10, 2, 0, 0, 0, DateTimeKind.Utc));
        File.WriteAllText(Path.Combine(logs, "spt", "spt20261003.log"), "new");
        File.WriteAllText(Path.Combine(logs, "Launcher.log"), "[SPTarkov.Core.Helpers.GameHelper] Recursive Removal: G:\\Games\\SPT\\Logs\n");
        Directory.CreateDirectory(Path.Combine(install, "BepInEx"));
        File.WriteAllText(Path.Combine(install, "BepInEx", "LogOutput.log"), "");
        var session = Path.Combine(install, "Logs", "log_2026.10.03_5-22-11_0.16.9.5.40743");
        Directory.CreateDirectory(session);
        File.WriteAllText(Path.Combine(session, "2026.10.03_5-22-11_0.16.9.5.40743 errors.log"), "");

        var files = LogFiles.Find(install);

        Assert.EndsWith("spt20261003.log", files.Server);
        Assert.NotNull(files.BepInEx);
        Assert.EndsWith(" errors.log", files.GameErrors);
        Assert.True(files.LauncherClearsGameLogs);
    }

    // Fork (1.5.3): the names in a real SPT 5.0 session's folder.
    [Fact]
    public void SPT_5s_errors_log_is_found_and_not_the_map_or_ai_one()
    {
        var root = Path.Combine(Path.GetTempPath(), "ssptmm-logs5-" + Guid.NewGuid().ToString("N"));
        const string name = "2026.12.27_17-05-09_1.3.5.1.48982";
        var session = Directory.CreateDirectory(Path.Combine(root, "Logs", "log_" + name)).FullName;
        try
        {
            foreach (var log in new[] { "aiErrors_000", "errors_000", "errors_001", "maperrors_000", "output_000" })
                File.WriteAllText(Path.Combine(session, $"{name} {log}.log"), "");

            Assert.EndsWith(" errors_001.log", LogFiles.Find(root).GameErrors);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_bare_at_line_under_a_failure_is_not_a_crash()
    {
        var found = Find(ServerLog(
            "[2026-09-29 04:17:15.327][Critical][SPTarkov.Server.Middleware.SptLoggerMiddleware] Error handling request: /x",
            "   at "));

        Assert.Equal(LogFindingKind.RequestFailed, Assert.Single(found).Kind);
    }
}
