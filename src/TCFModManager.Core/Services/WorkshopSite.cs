using System.Text.Json;
using System.Text.RegularExpressions;

namespace TCFModManager.Core.Services;

/// <summary>What the Workshop (Experimental) tab's page asked for.</summary>
public enum WorkshopSiteAction
{
    /// <summary>Which of these mods are subscribed to.</summary>
    States,
    Subscribe,
    Unsubscribe,
    Update,
    Open,

    /// <summary>Quick View: the mod clicked, then the page's mods in order for its arrows.</summary>
    Quick,
    DownloadOnly,
    AddToCollection,

    /// <summary>What the catalog says of one mod, for the card beside its tile.</summary>
    About,

    /// <summary>One version of a mod: the mod's number, then the version's.</summary>
    InstallVersion,

    /// <summary>A click on the page while SSPTMM's menu is open over it.</summary>
    Away,
}

/// <summary><paramref name="Ids"/> are addons' numbers when <paramref name="OfAddons"/>, mods' otherwise.</summary>
public sealed record WorkshopSiteRequest(WorkshopSiteAction Action, IReadOnlyList<int> Ids, bool OfAddons = false);

//
// Fork (1.5.2): the Workshop (Experimental) tab shows sp-mod.com itself in a web view, restyled, with
// SSPTMM's buttons on it. This is what may cross between the two: the numbers of mods, addons and
// versions, and one of a few words. Nothing else on a page is passed on, so nothing it says can reach the rest of the app -
// a file to install always comes from the API's catalog, never from an address the page gave.
//
public static class WorkshopSite
{
    public const string Home = "https://sp-mod.com/";
    public const string Mods = "https://sp-mod.com/mods";
    public const string Lists = "https://sp-mod.com/lists";

    // HUNCH: far more mods than one of the site's pages shows.
    public const int MostIds = 500;

    private static readonly Regex ItemPath = new(@"^/(mod|addon|user)/(\d{1,9})(?:/|$)", RegexOptions.Compiled);
    private static readonly Regex PlainVersion = new(@"^\d+(?:\.\d+){1,3}$", RegexOptions.Compiled);

    // The site's own file downloads: /mod/download/<id>/... and /addon/download/<id>/...
    private static readonly Regex DownloadPath = new(@"^/(?:mod|addon)/download/", RegexOptions.Compiled);

    /// <summary>The mod whose page <paramref name="url"/> is, or null for any other address.</summary>
    public static int? ModIdOf(string? url) => IdOf(url, "mod");

    public static int? AddonIdOf(string? url) => IdOf(url, "addon");

    /// <summary>The member whose page <paramref name="url"/> is.</summary>
    public static int? AuthorIdOf(string? url) => IdOf(url, "user");

    private static int? IdOf(string? url, string kind) =>
        Page(url) is { } uri && ItemPath.Match(uri.AbsolutePath) is { Success: true } match && match.Groups[1].Value == kind
            && int.TryParse(match.Groups[2].Value, out var id) && id > 0 ? id : null;

    /// <summary>The site's mods in one of its own orders (created, updated, endorsed...), for one SPT
    /// version when it is known; the site starts with its newest otherwise.</summary>
    public static string ModsFor(string? order, string? sptVersion)
    {
        // The most mods the site's own box offers short of 50: fewer pages asked for while scrolling.
        var query = new List<string> { "perPage=24" };
        if (order is not null) query.Add("order=" + Uri.EscapeDataString(order));
        if (sptVersion is not null && PlainVersion.IsMatch(sptVersion)) query.Add("versions%5B0%5D=" + sptVersion);
        return Mods + "?" + string.Join('&', query);
    }

    /// <summary>The site's list of mods with the filters <paramref name="url"/> has, from its first
    /// page; null for any other address.</summary>
    public static string? ListOf(string? url)
    {
        if (Page(url) is not { AbsolutePath: "/mods" } uri) return null;

        var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !part.StartsWith("page=", StringComparison.Ordinal)).ToList();
        return query.Count == 0 ? Mods : Mods + "?" + string.Join('&', query);
    }

    public static bool IsDownload(string? url) => Page(url) is { } uri && DownloadPath.IsMatch(uri.AbsolutePath);

    /// <summary>True for a page the tab shows itself; anything else opens in the browser.</summary>
    public static bool ShowsHere(string? url) => (Page(url) is not null && !IsDownload(url)) || IsDiscordSignIn(url);

    /// <summary>True where the page's buttons are listened to: the site itself, over https.</summary>
    public static bool IsTrusted(string? url) => Page(url) is not null;

    /// <summary>What a page's message asks for; null for anything not exactly that, or without
    /// <paramref name="key"/>, which only SSPTMM's own script on the page has.</summary>
    public static WorkshopSiteRequest? Parse(string? json, string key)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 16_384) return null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("key", out var given) || given.ValueKind != JsonValueKind.String || given.GetString() != key
                || !root.TryGetProperty("action", out var name) || name.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("ids", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            WorkshopSiteAction? action = name.GetString() switch
            {
                "states" => WorkshopSiteAction.States,
                "subscribe" => WorkshopSiteAction.Subscribe,
                "unsubscribe" => WorkshopSiteAction.Unsubscribe,
                "update" => WorkshopSiteAction.Update,
                "open" => WorkshopSiteAction.Open,
                "quick" => WorkshopSiteAction.Quick,
                "download" => WorkshopSiteAction.DownloadOnly,
                "collect" => WorkshopSiteAction.AddToCollection,
                "about" => WorkshopSiteAction.About,
                "version" => WorkshopSiteAction.InstallVersion,
                "away" => WorkshopSiteAction.Away,
                _ => null,
            };
            if (action is not { } wanted) return null;

            var ofAddons = root.TryGetProperty("of", out var of) && of.ValueKind == JsonValueKind.String && of.GetString() == "addon";
            if (ofAddons && wanted is not (WorkshopSiteAction.States or WorkshopSiteAction.Subscribe or WorkshopSiteAction.Open)) return null;

            var ids = new List<int>();
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var id) || id <= 0) return null;
                if (wanted != WorkshopSiteAction.States || !ids.Contains(id)) ids.Add(id);
                if (ids.Count > MostIds) return null;
            }

            var fits = wanted switch
            {
                WorkshopSiteAction.States or WorkshopSiteAction.Quick => ids.Count > 0,
                WorkshopSiteAction.InstallVersion => ids.Count == 2,
                WorkshopSiteAction.Away => ids.Count == 0,
                _ => ids.Count == 1, // the one that was clicked
            };
            return fits ? new(wanted, ids, ofAddons) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Uri? Page(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
            && string.IsNullOrEmpty(uri.UserInfo) && uri.Host.Equals("sp-mod.com", StringComparison.OrdinalIgnoreCase) ? uri : null;

    // Signing in to sp-mod.com with Discord goes through Discord's own page and comes back.
    private static bool IsDiscordSignIn(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo) && uri.Host.Equals("discord.com", StringComparison.OrdinalIgnoreCase)
        && (uri.AbsolutePath.StartsWith("/oauth2/", StringComparison.Ordinal)
            || uri.AbsolutePath.StartsWith("/api/oauth2/", StringComparison.Ordinal)
            || uri.AbsolutePath == "/login");
}
