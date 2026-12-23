using System.Text.Json;
using System.Text.RegularExpressions;

namespace TCFModManager.Core.Services;

/// <summary>What the Workshop (Experimental) tab's page asked for.</summary>
public enum WorkshopSiteAction
{
    /// <summary>Which of these mods are subscribed to.</summary>
    States,
    Subscribe,
    Update,
    Open,
}

public sealed record WorkshopSiteRequest(WorkshopSiteAction Action, IReadOnlyList<int> ModIds);

//
// Fork (1.5.2): the Workshop (Experimental) tab shows sp-mod.com itself in a web view, restyled, with
// SSPTMM's Subscribe buttons on it. This is what may cross between the two: mod numbers and one of
// four words. Nothing else on a page is passed on, so nothing it says can reach the rest of the app -
// a file to install always comes from the API's catalog, never from an address the page gave.
//
public static class WorkshopSite
{
    public const string Mods = "https://sp-mod.com/mods";
    public const string Lists = "https://sp-mod.com/lists";

    // HUNCH: far more mods than one of the site's pages shows.
    public const int MostIds = 500;

    private static readonly Regex ModPath = new(@"^/mod/(\d{1,9})(?:/|$)", RegexOptions.Compiled);

    // The site's own file downloads: /mod/download/<id>/... and /addon/download/<id>/...
    private static readonly Regex DownloadPath = new(@"^/(?:mod|addon)/download/", RegexOptions.Compiled);

    /// <summary>The mod whose page <paramref name="url"/> is, or null for any other address.</summary>
    public static int? ModIdOf(string? url) =>
        Page(url) is { } uri && ModPath.Match(uri.AbsolutePath) is { Success: true } match
            && int.TryParse(match.Groups[1].Value, out var id) && id > 0 ? id : null;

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
                "update" => WorkshopSiteAction.Update,
                "open" => WorkshopSiteAction.Open,
                _ => null,
            };
            if (action is not { } wanted) return null;

            var ids = new List<int>();
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var id) || id <= 0) return null;
                if (!ids.Contains(id)) ids.Add(id);
                if (ids.Count > MostIds) return null;
            }

            // Everything but asking is for the one mod that was clicked.
            return ids.Count == 0 || (wanted != WorkshopSiteAction.States && ids.Count != 1) ? null : new(wanted, ids);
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
