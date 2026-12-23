using TCFModManager.Core.Models;

namespace TCFModManager.App.Services;

/// <summary>An sp-mod.com member as far as the app knows them without asking: their id when known,
/// their name, and their pictures.</summary>
public sealed record AuthorRef(int? Id, string Name, string? Avatar, string? Cover);

//
// Who the authors are. Most are already in the catalog - every mod and addon carries its owner and
// co-authors, with their ids - so a name is looked up there without a request. Fork (1.5.1): members'
// own pages are not read; what only they show is on sp-mod.com.
//
public sealed class AuthorDirectory
{
    /// <summary>The author of that name among the catalog's mods and addons, if any.</summary>
    public AuthorRef? FindByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;

        var owner = Owners().FirstOrDefault(o => string.Equals(o.Name?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
        return owner is null ? null : From(owner);
    }

    /// <summary>The author with that sp-mod.com id among the catalog's mods and addons, if any.</summary>
    public AuthorRef? FindById(int id)
    {
        var owner = Owners().FirstOrDefault(o => o.Id == id);
        return owner is null ? null : From(owner);
    }

    private static AuthorRef From(Owner owner) =>
        new(owner.Id > 0 ? owner.Id : null, owner.Name ?? string.Empty,
            string.IsNullOrWhiteSpace(owner.ProfilePhotoUrl) ? null : owner.ProfilePhotoUrl,
            string.IsNullOrWhiteSpace(owner.CoverPhotoUrl) ? null : owner.CoverPhotoUrl);

    // Owners first: a co-author entry can carry less than the same person's own listing.
    private static IEnumerable<Owner> Owners()
    {
        foreach (var mod in AppServices.ModCache.AllMods)
        {
            if (mod.Owner is { } owner) yield return owner;
        }

        foreach (var addon in AppServices.Addons.AllAddons)
        {
            if (addon.Owner is { } owner) yield return owner;
        }

        foreach (var mod in AppServices.ModCache.AllMods)
        {
            foreach (var coAuthor in mod.AdditionalAuthors ?? []) yield return coAuthor;
        }

        foreach (var addon in AppServices.Addons.AllAddons)
        {
            foreach (var coAuthor in addon.AdditionalAuthors ?? []) yield return coAuthor;
        }
    }
}
