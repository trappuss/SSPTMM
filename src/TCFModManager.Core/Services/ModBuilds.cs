using TCFModManager.Core.Models;

namespace TCFModManager.Core.Services;

//
// Fork (1.4.13): which of a version's files is for this SPT. Since SPT 5.0 a version on sp-mod.com can
// hold several builds, each with its own SPT range, size and link, and the version's own link serves
// the one uploaded first, whatever SPT asks: Volcano's Subtitle 2.4.3 gave its 5.0 file to a 4.1
// install (measured 2026-12-22).
//
public static class ModBuilds
{
    /// <summary>The build for this SPT, or null when none is or the SPT version is not known. One whose
    /// range allows it as written comes before one that does only as SPT ranges are read
    /// (SptVersionBounds.Contains).</summary>
    public static ModVersionBuild? Pick(IReadOnlyList<ModVersionBuild>? builds, string? sptVersion)
    {
        if (builds is null || string.IsNullOrWhiteSpace(sptVersion)) return null;

        var usable = builds.Where(b => !string.IsNullOrWhiteSpace(b.Link)).ToList();
        return usable.FirstOrDefault(b => ModVersionMatcher.IsSatisfiedBy(b.SptVersionConstraint, sptVersion) == true)
            ?? usable.FirstOrDefault(b => SptVersionMatcher.IsSatisfiedBy(b.SptVersionConstraint, sptVersion) == true);
    }

    /// <summary>The version with the link, size and SPT range of its build for this SPT. The version
    /// itself, unchanged, when it has a single file, none of its builds fits, or its link is a file on
    /// this PC. Never changes the one passed in: it can be the catalog's own.</summary>
    public static ModVersion ForSpt(ModVersion version, string? sptVersion)
    {
        if (version.Builds is not { Count: > 1 } builds || LocalArchive.TryGetPath(version.Link, out _)) return version;

        return Pick(builds, sptVersion) is { } build ? version.WithBuild(build) : version;
    }
}
