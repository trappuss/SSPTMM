using System.Text.Json;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;
using TCFModManager.Core.Serialization;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork (1.4.13): versions on sp-mod.com with a file for each SPT line, and ranges in parts.
public sealed class ForkBuildsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "builds-" + Guid.NewGuid().ToString("N"));

    public ForkBuildsTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // ---- "a || b" ----

    [Theory]
    [InlineData("~5.0.0 || ~4.1.0", "4.1.7", true)]
    [InlineData("~5.0.0 || ~4.1.0", "5.0.0", true)]
    [InlineData("4.1.*||5.0.*", "5.0.1", true)]
    [InlineData("~5.0.0 || ~4.1.6", "4.1.5", false)]
    [InlineData("~4.0.13 || ~5.0.0", "4.1.6", false)] // the gap between them is not allowed
    [InlineData("~4.1 || ~4.0.13 || ~3.11", "3.11.4", true)]
    [InlineData("~4.1 || nonsense", "4.1.0", true)]
    [InlineData("~4.1 || nonsense", "5.0.0", null)] // the part not read could allow it
    [InlineData("nonsense || nonsense", "5.0.0", null)]
    public void Either_side_of_a_range_can_fit(string constraint, string spt, bool? expected)
    {
        Assert.Equal(expected, SptVersionMatcher.IsSatisfiedBy(constraint, spt));
        Assert.Equal(expected, ModVersionMatcher.IsSatisfiedBy(constraint, spt));
    }

    [Fact]
    public void Each_side_shows_on_its_own_release_line()
    {
        const string range = "~4.0.13 || ~5.0.0";
        Assert.True(SptVersionRange.IntersectsReleaseLine(range, 4, 0));
        Assert.False(SptVersionRange.IntersectsReleaseLine(range, 4, 1));
        Assert.True(SptVersionRange.IntersectsReleaseLine(range, 5, 0));
        Assert.Null(SptVersionRange.UnionForLine([range], 4, 1));

        Assert.Equal("5.0.x or 4.1.x", SptVersionRangeFormatter.Format("~5.0.0 || ~4.1.0"));
        Assert.Null(SptVersionRangeFormatter.Format("~5.0.0 || nonsense"));

        var releases = SptReleases.FromApi(new[] { "5.0.0", "4.1.7", "4.0.14" }.Select(v => new SptVersion { Version = v }));
        Assert.Equal(["5.0.0", "4.0.14"], SptReleases.Supported([range], releases).Select(r => r.Label));
        Assert.Null(SptReleases.NewestSupportedOnLine([range], releases, 4, 1));
        Assert.True(SptReleases.ReachesFloor([range]));
        Assert.False(SptReleases.ReachesFloor(["~3.8 || ~3.9"]));
    }

    // ---- Builds ----

    private static ModVersion TwoBuilds(string first = "~5.0.0", string second = "~4.1.0") => new()
    {
        Id = 17905,
        Version = "2.4.3",
        Link = "https://example.test/2.4.3",
        ContentLength = 500,
        SptVersionConstraint = $"{first} || {second}",
        Builds =
        [
            new() { Id = 1, Link = "https://example.test/2.4.3/1", ContentLength = 500, SptVersionConstraint = first },
            new() { Id = 2, Link = "https://example.test/2.4.3/2", ContentLength = 410, SptVersionConstraint = second },
        ],
    };

    [Theory]
    [InlineData("4.1.7", 2)]
    [InlineData("5.0.0", 1)]
    public void The_file_for_this_SPT_is_the_one_used(string spt, int build)
    {
        var version = TwoBuilds();
        var picked = ModBuilds.ForSpt(version, spt);

        Assert.Equal(build, picked.BuildId);
        Assert.EndsWith("/" + build, picked.Link);
        Assert.Equal(build == 1 ? 500 : 410, picked.ContentLength);
        Assert.True(SptVersionMatcher.IsSatisfiedBy(picked.SptVersionConstraint, spt));

        // The catalog's own is not touched.
        Assert.Null(version.BuildId);
        Assert.Equal("https://example.test/2.4.3", version.Link);
    }

    [Fact]
    public void Otherwise_the_version_is_used_as_it_came()
    {
        var version = TwoBuilds();
        Assert.Same(version, ModBuilds.ForSpt(version, "4.0.13"));
        Assert.Same(version, ModBuilds.ForSpt(version, null));

        var single = new ModVersion { Link = "x", Builds = [version.Builds![0]] };
        Assert.Same(single, ModBuilds.ForSpt(single, "5.0.0"));
        var none = new ModVersion { Link = "x" };
        Assert.Same(none, ModBuilds.ForSpt(none, "5.0.0"));
    }

    [Fact]
    public void A_build_that_names_this_SPT_comes_before_one_that_only_reaches_it() =>
        Assert.Equal(2, ModBuilds.ForSpt(TwoBuilds("5.0.0", "5.0.1"), "5.0.1").BuildId);

    [Fact]
    public void Builds_are_read_from_the_site()
    {
        var version = JsonSerializer.Deserialize<ModVersion>(
            """{"id":17905,"version":"2.4.3","builds":[{"id":33134,"link":"a","content_length":7122761,"spt_version_constraint":"~5.0.0","verification_status":"passed"}]}""",
            SpModJson.Options)!;

        var build = Assert.Single(version.Builds!);
        Assert.Equal((33134, "a", 7122761L, "~5.0.0"), (build.Id, build.Link, build.ContentLength!.Value, build.SptVersionConstraint));
    }

    [Fact]
    public void Each_build_is_kept_apart_and_a_single_file_as_before()
    {
        var cache = new ModArchiveCache(_root, 1000);
        var target = new InstallTarget(3586, false, "x", null, null, null);
        var version = TwoBuilds();

        Assert.Equal("mod-3586-17905.archive", Path.GetFileName(cache.PathFor(target, version)));
        Assert.Equal("mod-3586-17905-1.archive", Path.GetFileName(cache.PathFor(target, ModBuilds.ForSpt(version, "5.0.0"))));
        Assert.Equal("mod-3586-17905-2.archive", Path.GetFileName(cache.PathFor(target, ModBuilds.ForSpt(version, "4.1.7"))));
    }

    private static InstalledModRecord Installed(long? listed, int? build = null) => new()
    {
        ModId = 3586, Name = "x", VersionId = 17905, Version = "2.4.3", InstalledAt = DateTimeOffset.UnixEpoch,
        ListedBytes = listed, BuildId = build,
    };

    private static ModVersionSummary[] Listing(long second = 410) =>
    [
        new()
        {
            Id = 17905, Version = "2.4.3", ContentLength = 500,
            Builds =
            [
                new() { Id = 1, Link = "a", ContentLength = 500, SptVersionConstraint = "~5.0.0" },
                new() { Id = 2, Link = "b", ContentLength = second, SptVersionConstraint = "~4.1.0" },
            ],
        },
    ];

    [Fact]
    public void The_second_file_is_not_taken_for_a_re_upload()
    {
        Assert.Null(ReuploadCheck.Find(Installed(410, 2), Listing(), "4.1.7"));
        Assert.Null(ReuploadCheck.Find(Installed(410), Listing(), "4.1.7"));
        Assert.Null(ReuploadCheck.Find(Installed(null), Listing(), "4.1.7"));
        Assert.Null(ReuploadCheck.Find(Installed(77), Listing(), "4.1.7")); // which build it was cannot be told

        Assert.Equal(ReuploadKind.ListingChanged, ReuploadCheck.Find(Installed(410, 2), Listing(second: 420), "4.1.7")?.Kind);

        // Build 2 was taken down and another put up in its place.
        Assert.Equal(ReuploadKind.ListingChanged, ReuploadCheck.Find(Installed(420, 9), Listing(), "4.1.7")?.Kind);
        Assert.Null(ReuploadCheck.Find(Installed(420, 9), Listing(), "4.0.13"));

        // A catalog read before the site had builds.
        ModVersionSummary[] old = [new() { Id = 17905, Version = "2.4.3", ContentLength = 500 }];
        Assert.Null(ReuploadCheck.Find(Installed(410, 2), old, "4.1.7"));
    }

    [Fact]
    public void A_download_installed_by_hand_keeps_which_build_it_was()
    {
        var manifest = new ModInstallManifestService(Path.Combine(_root, "installed-mods.json"));
        manifest.Save(new ModInstallManifest { Mods = [Installed(410)] });

        var record = manifest.ConfirmDownload(new DownloadedModRecord
        {
            ModId = 3586, Name = "x", VersionId = 17905, Version = "2.4.3", BuildId = 2,
            DownloadedAt = DateTimeOffset.UnixEpoch, ArchivePath = "x",
        });

        Assert.Equal((true, 2), (record.IsAppManaged, record.BuildId));
    }

    [Fact]
    public void The_file_for_another_SPT_is_said()
    {
        foreach (var record in new[] { Installed(500, 1), Installed(500) })
        {
            var found = ReuploadCheck.Find(record, Listing(), "4.1.7");
            Assert.Equal(ReuploadKind.OtherBuild, found?.Kind);
            Assert.Equal((500L, 410L), (found!.Before!.Value, found.Now));
        }

        Assert.Null(ReuploadCheck.Find(Installed(500, 1), Listing(), "5.0.0"));
        Assert.Null(ReuploadCheck.Find(Installed(500, 1), Listing(), "4.0.13")); // nothing better to get
        Assert.Null(ReuploadCheck.Find(Installed(500, 1), Listing(), null));
    }

    [Fact]
    public void Moving_to_5_asks_for_the_version_again_when_it_has_another_file_for_it()
    {
        var version = Listing()[0];
        version.SptVersionConstraint = "~5.0.0 || ~4.1.0";
        Mod[] catalog = [new() { Id = 3586, Versions = [version] }];
        SptUpgradeInput[] installed = [new("x", 3586, "2.4.3")];

        var moving = Assert.Single(SptUpgradeReport.Build(installed, catalog, "5.0.0", "4.1.6"));
        Assert.Equal((SptUpgradeStanding.UpdateNeeded, true), (moving.Standing, moving.OtherBuild));

        var patch = Assert.Single(SptUpgradeReport.Build(installed, catalog, "4.1.7", "4.1.6"));
        Assert.Equal((SptUpgradeStanding.Ready, false), (patch.Standing, patch.OtherBuild));
    }
}
