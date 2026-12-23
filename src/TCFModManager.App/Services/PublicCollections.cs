using System.Security.Cryptography;
using System.Text;
using TCFModManager.Core.Models;
using TCFModManager.Core.SpModLists;

namespace TCFModManager.App.Services;

//
// The copies this install holds of sp-mod.com's public lists, subscribed to before 1.5.1. Each is an
// ordinary imported mod list, with one id per sp-mod.com list and a link back to its page.
//
// Fork (1.5.1): new ones can't be added - a list is only on sp-mod.com's website, which its terms
// don't allow an app to read. A copy opens and applies as it was saved.
//
public static class PublicCollections
{
    /// <summary>The id the copy of sp-mod.com list <paramref name="listId"/> is stored under:
    /// the same every time, on every machine.</summary>
    public static Guid IdFor(int listId)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes($"sp-mod.com/list/{listId}"));
        return new Guid(hash);
    }

    /// <summary>This install's copy of an sp-mod.com list, if it has subscribed to it.</summary>
    public static ModList? Stored(int listId) => AppServices.ModLists.Find(IdFor(listId));

    /// <summary>The sp-mod.com list a stored list was taken from, if it was.</summary>
    public static bool TryGetSource(ModList list, out int id, out string slug) =>
        SpModListAddress.TryParse(list.Link, out id, out slug);

    /// <summary>The page a stored list was copied from, if it was. Put together again from its id and
    /// name rather than taken from the file.</summary>
    public static string? SourceUrl(ModList list) =>
        TryGetSource(list, out var id, out var slug) ? SpModListAddress.For(id, slug) : null;

    public static Dictionary<int, Mod> CatalogById() =>
        AppServices.ModCache.AllMods.GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.First());
}
