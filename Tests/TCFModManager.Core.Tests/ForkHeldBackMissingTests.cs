using System.Text.Json;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;
using TCFModManager.Core.SpModApi;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork (1.4.10): an update held back for a mod it needs, as ECOT 2.0.2 on SPT 4.1.6 - it needs
// WTT - CommonLib 3.0.8, which sp-mod.com lists for SPT 4.1.3 only (read on 2026-11-27).
public class ForkHeldBackMissingTests
{
    private const int Ecot = 2195;

    private const string EcotMissing = """
        {"current_version":{"id":15704,"mod_id":2195,"name":"ECOT","version":"2.0.1"},
         "latest_version":{"id":17141,"version":"2.0.2","spt_versions":["4.1.6"]},
         "block_reason":"missing_dependency"}
        """;

    private const string EcotTree = """
        {"success":true,"data":{"2195:2.0.2":[
          {"id":1263,"name":"Epic's All in One","latest_compatible_version":{"id":17118,"version":"5.0.4"},"conflict":false,"dependencies":[
            {"id":2310,"name":"WTT - CommonLib","latest_compatible_version":{"id":16720,"version":"3.0.7"},"conflict":true,"dependencies":[]}]},
          {"id":2310,"name":"WTT - CommonLib","latest_compatible_version":null,"conflict":true,"dependencies":[]}]}}
        """;

    private static List<ModBlockedUpdateEntry> Blocked(string json) =>
        JsonSerializer.Deserialize<List<ModBlockedUpdateEntry>>(
            "[" + json + "]", new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower })!;

    [Fact]
    public async Task The_mod_with_no_fitting_version_is_named()
    {
        var handler = new RoutingHandler(_ => EcotTree);
        using var client = new SpModApiClient(new HttpClient(handler));

        var missing = await new UpdateCheckService(client).MissingForAsync(Blocked(EcotMissing), "4.1.6");

        Assert.Equal(["WTT - CommonLib"], missing[Ecot]);

        // Asked about the release held back, not the one installed.
        Assert.Equal("2.0.2", RoutingHandler.Mods(Assert.Single(handler.Requests))[Ecot]);
    }

    [Fact]
    public async Task An_update_held_back_for_another_reason_asks_nothing()
    {
        var handler = new RoutingHandler(_ => EcotTree);
        using var client = new SpModApiClient(new HttpClient(handler));

        var missing = await new UpdateCheckService(client).MissingForAsync(
            Blocked(EcotMissing.Replace("missing_dependency", "chain_dependency_conflict", StringComparison.Ordinal)), "4.1.6");

        Assert.Empty(missing);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task A_failed_read_names_nothing()
    {
        var handler = new RoutingHandler(_ => throw new HttpRequestException("offline"));
        using var client = new SpModApiClient(new HttpClient(handler));

        Assert.Empty(await new UpdateCheckService(client).MissingForAsync(Blocked(EcotMissing), "4.1.6"));
    }

    // Fork (1.4.11): Shinni's 1.0 QuestsBackport 0.4.5 and 0.4.6 need the same (read on 2026-11-28).
    private const string ShinniChained = """
        {"current_version":{"id":17142,"mod_id":3340,"name":"Shinni's 1.0 QuestsBackport","version":"0.4.5"},
         "latest_version":{"id":17146,"version":"0.4.6","spt_versions":["4.1.6"]},
         "block_reason":"chain_dependency_conflict"}
        """;

    private static string ShinniTrees(string backportFor046) => $$$"""
        {"success":true,"data":{
          "3340:0.4.5":[{"id":2310,"name":"WTT - CommonLib","latest_compatible_version":{"id":1,"version":"3.0.7"},"dependencies":[]},
                        {"id":2512,"name":"WTT - Content Backport","latest_compatible_version":{"id":2,"version":"2.0.5"},"dependencies":[]}],
          "3340:0.4.6":[{"id":2512,"name":"WTT - Content Backport","latest_compatible_version":{"id":3,"version":"{{{backportFor046}}}"},"dependencies":[]},
                        {"id":2310,"name":"WTT - CommonLib","latest_compatible_version":{"id":1,"version":"3.0.7"},"dependencies":[]}]}}
        """;

    [Fact]
    public async Task An_update_that_needs_what_the_installed_version_needs_is_told_apart()
    {
        var handler = new RoutingHandler(_ => ShinniTrees("2.0.5"));
        using var client = new SpModApiClient(new HttpClient(handler));

        var same = await new UpdateCheckService(client).SameNeedsAsync(Blocked(ShinniChained), "4.1.6");

        Assert.Equal([3340], same);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task An_update_that_needs_something_else_is_not()
    {
        using var client = new SpModApiClient(new HttpClient(new RoutingHandler(_ => ShinniTrees("2.0.7"))));

        Assert.Empty(await new UpdateCheckService(client).SameNeedsAsync(Blocked(ShinniChained), "4.1.6"));
    }

    [Fact]
    public async Task Only_an_unnamed_chain_conflict_is_compared()
    {
        var handler = new RoutingHandler(_ => ShinniTrees("2.0.5"));
        using var client = new SpModApiClient(new HttpClient(handler));

        Assert.Empty(await new UpdateCheckService(client).SameNeedsAsync(Blocked(EcotMissing), "4.1.6"));
        Assert.Empty(handler.Requests);
    }

    // Fork (1.4.11): DynamicMaps Extended, switched off, blocks Dynamic Maps 1.3.1 (read on 2026-11-30).
    private const string DynamicMapsBlocked = """
        {"current_version":{"id":1,"mod_id":1431,"name":"Dynamic Maps","version":"1.3.0"},
         "latest_version":{"id":2,"version":"1.3.1","spt_versions":["4.1.6"]},
         "block_reason":"dependency_constraint_violation",
         "blocking_mods":[{"mod_id":3097,"mod_name":"DynamicMaps Extended","constraint":"1.2.1"}]}
        """;

    [Fact]
    public async Task A_mod_that_is_off_blocks_nothing()
    {
        var handler = new RoutingHandler(uri => """
            {"success":true,"data":{"spt_version":"4.1.6","updates":[],"blocked_updates":[BLOCKED],"up_to_date":[],"incompatible_with_spt":[]}}
            """.Replace("BLOCKED", RoutingHandler.Mods(uri).ContainsKey(3097) ? DynamicMapsBlocked : "", StringComparison.Ordinal));
        using var client = new SpModApiClient(new HttpClient(handler));
        var checker = new UpdateCheckService(client);
        var blocked = Blocked(DynamicMapsBlocked);

        Assert.Empty(await checker.BlockedByEnabledAsync([(1431, "1.3.0")], 2, blocked, "4.1.6"));
        Assert.Single(handler.Requests);

        // Both on: what was blocked stands, and nothing more is asked.
        Assert.Same(blocked, await checker.BlockedByEnabledAsync([(1431, "1.3.0"), (3097, "2.5.2")], 2, blocked, "4.1.6"));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Leaving_a_mod_out_blocks_nothing_new()
    {
        using var client = new SpModApiClient(new HttpClient(new RoutingHandler(_ => """
            {"success":true,"data":{"spt_version":"4.1.6","updates":[],"blocked_updates":[ECOT,SHINNI],"up_to_date":[],"incompatible_with_spt":[]}}
            """.Replace("ECOT", EcotMissing, StringComparison.Ordinal).Replace("SHINNI", ShinniChained, StringComparison.Ordinal))));

        var left = await new UpdateCheckService(client).BlockedByEnabledAsync(
            [(Ecot, "2.0.1"), (3340, "0.4.5")], 3, Blocked(ShinniChained), "4.1.6");

        Assert.Equal(3340, Assert.Single(left).CurrentVersion?.ModId);
    }

    [Fact]
    public async Task What_was_blocked_stands_when_asking_again_fails()
    {
        using var client = new SpModApiClient(new HttpClient(new RoutingHandler(_ => throw new HttpRequestException("offline"))));
        var blocked = Blocked(DynamicMapsBlocked);

        Assert.Same(blocked, await new UpdateCheckService(client).BlockedByEnabledAsync([(1431, "1.3.0")], 2, blocked, "4.1.6"));
    }

    [Theory]
    [InlineData("1.4.10", "1.4.10.1", VersionChangeKind.Patch)]
    [InlineData("1.4.10.1", "1.4.10", VersionChangeKind.None)]
    [InlineData("1.4.10.1", "1.4.10.1", VersionChangeKind.None)]
    [InlineData("1.4.10.1", "1.4.11", VersionChangeKind.Patch)]
    [InlineData("1.4.10.2", "v1.4.10.10", VersionChangeKind.Patch)]
    public void A_fourth_number_counts(string installed, string candidate, VersionChangeKind expected)
    {
        Assert.Equal(expected, SemanticVersion.Classify(installed, candidate));
        Assert.True(SemanticVersion.TryParse("v1.4.10.1", out var parsed));
        Assert.Equal("1.4.10.1", parsed.Value.ToString());
    }

    [Fact]
    public void A_held_back_mod_has_its_listing_read_again()
    {
        var check = new InstalledUpdateCheck([7], [8]) { Blocked = Blocked(EcotMissing) };

        Assert.Equal([7, 8, Ecot], check.ToRefetch);
    }
}
