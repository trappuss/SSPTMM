using TCFModManager.Core.Services;

namespace TCFModManager.Core.Models;

// A mod as returned by /mods and /mod/{modId}. Most fields are nullable since the API's "fields" parameter can request a subset; only "id" is guaranteed.
public sealed class Mod
{
    public int Id { get; set; }
    public int? HubId { get; set; }
    public string? Guid { get; set; }
    public string? Name { get; set; }
    public string? Slug { get; set; }
    public string? Teaser { get; set; }

    // Only present on /mod/{modId} (not in the /mods list).
    public string? Description { get; set; }

    public string? Thumbnail { get; set; }
    public int? Downloads { get; set; }
    public int? FavouritesCount { get; set; }

    // Endorsements are a separate, later sp-mod.com feature to favourites and count independently.
    // Mods published before it existed report 0 rather than null, so a null here means the field
    // wasn't returned (an old cache, or a "fields" subset), not that nobody has endorsed the mod.
    public int? EndorsementsCount { get; set; }

    public Owner? Owner { get; set; }
    public List<Owner>? AdditionalAuthors { get; set; }
    public List<SourceCodeLink>? SourceCodeLinks { get; set; }
    public string? DetailUrl { get; set; }
    public bool? FikaCompatibility { get; set; }

    //
    // Fork (1.4.5): Fika compatible, incompatible, or not said. The mod's own flag only says yes or
    // no; its versions say which no - "incompatible" or "unknown" - so the newest one decides.
    //
    public FikaStatus Fika =>
        FikaCompatibility == true ? FikaStatus.Compatible
        : Versions?.NewestFirst().FirstOrDefault() is { } newest
          && string.Equals(newest.FikaCompatibility, "incompatible", StringComparison.OrdinalIgnoreCase)
            ? FikaStatus.Incompatible
            : FikaStatus.Unknown;

    public bool? Featured { get; set; }
    public bool? ContainsAds { get; set; }
    public bool? ContainsAiContent { get; set; }
    public string? CustomAiDisclosure { get; set; }
    public bool? ShowsProfileBindingNotice { get; set; }
    public bool? CheatNotice { get; set; }
    public int? CategoryId { get; set; }

    // Present when requested via include=category.
    public ModCategory? Category { get; set; }

    // Present when requested via include=license.
    public License? License { get; set; }

    // The mod's latest versions (present only when requested via include=versions; limited to 6).
    public List<ModVersionSummary>? Versions { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    // Fork (1.4.9): as sp-mod.com sent it - without the versions added for this install's SPT
    // (ModVersionSummary.AddedForSpt). This object when it has none.
    public Mod AsListed()
    {
        if (Versions is null || !Versions.Any(v => v.AddedForSpt)) return this;

        var copy = (Mod)MemberwiseClone();
        copy.Versions = [.. Versions.Where(v => !v.AddedForSpt)];
        return copy;
    }
}

// The limited version info embedded on a Mod via include=versions.
public sealed class ModVersionSummary
{
    public int Id { get; set; }
    public string? Version { get; set; }
    public string? SptVersionConstraint { get; set; }
    public int? Downloads { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }

    // Fork: also sent with include=versions, kept for ReuploadCheck. Null in a catalog cached before.
    public long? ContentLength { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }

    // Fork (1.4.5): "compatible", "incompatible" or "unknown" - see Mod.Fika.
    public string? FikaCompatibility { get; set; }

    // Fork (1.4.13): see ModBuilds. Null in a catalog cached before.
    public List<ModVersionBuild>? Builds { get; set; }

    // Fork (1.4.9): not one of the versions sp-mod.com sent with the list, but one asked for
    // separately because it runs on this install's SPT (OlderSptVersions). Not saved, and left out
    // when two listings are compared, so it never reads as the mod's releases having changed.
    [System.Text.Json.Serialization.JsonIgnore]
    public bool AddedForSpt { get; set; }
}

// Fork (1.4.5): what sp-mod.com says about a mod and Fika.
public enum FikaStatus
{
    Unknown,
    Compatible,
    Incompatible,
}
