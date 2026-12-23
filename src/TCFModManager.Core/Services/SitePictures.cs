namespace TCFModManager.Core.Services;

//
// Fork (1.5.1): pictures kept on sp-mod.com are for its own website, and it offers no way for other
// programs to show them. So none is asked for: whatever would show one draws a tile of its own
// instead, or does without. Pictures on other hosts (YouTube's stills, an image host an author
// linked to) are not affected.
//
public static class SitePictures
{
    /// <summary>True for a picture on sp-mod.com or any host under it.</summary>
    public static bool IsSites(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)
        && uri.IdnHost.TrimEnd('.') is var host
        && (host.Equals("sp-mod.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".sp-mod.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>The address, or null when there is none this app may load.</summary>
    public static string? Loadable(string? url) => string.IsNullOrWhiteSpace(url) || IsSites(url) ? null : url;

    /// <summary>True for a mod's or an addon's own picture, which a tile stands in for. A member's
    /// photo or a list's cover has an icon under it already.</summary>
    public static bool IsModPicture(string? url) =>
        IsSites(url)
        && new Uri(url!.Trim()).AbsolutePath is var path
        && (path.StartsWith("/mods/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/addons/", StringComparison.OrdinalIgnoreCase));

    /// <summary>Which of <paramref name="count"/> tiles an address gets: the same one every time.</summary>
    public static int TileOf(string url, int count)
    {
        // FNV-1a: string.GetHashCode differs from one start of the app to the next.
        var hash = 2166136261u;
        foreach (var ch in url) hash = (hash ^ ch) * 16777619u;
        return (int)(hash % (uint)count);
    }
}
