namespace TCFModManager.Core.SpModLists;

// Fork (1.5.1): addresses only. sp-mod.com's lists and members' pages used to be read from its
// website here; its terms do not allow that, and its API has neither, so they open in the browser.

/// <summary>Reading and writing a list's address on sp-mod.com.</summary>
public static class SpModListAddress
{
    public const string Site = "https://sp-mod.com";

    /// <summary>Everyone's public lists.</summary>
    public const string AllLists = Site + "/lists";

    public static string For(int id, string slug) => $"{Site}/list/{id}/{slug}";

    // A member's page. Any slug is sent on to theirs; without one, a 404.
    public static string ForUser(int id) => $"{Site}/user/{id}/u";

    private static readonly System.Text.RegularExpressions.Regex Pattern = new(
        @"(?:^|/)list/(\d+)/([A-Za-z0-9\-_]+)",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>A list's id and slug out of its address - pasted with or without https://, a
    /// trailing slash or a query.</summary>
    public static bool TryParse(string? text, out int id, out string slug)
    {
        id = 0;
        slug = string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var trimmed = text.Trim();
        var match = Pattern.Match(trimmed);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out id) || id <= 0) return false;

        // Something else's address with /list/ in it is not a list on sp-mod.com.
        if (trimmed.Contains("://", StringComparison.Ordinal)
            && !trimmed.StartsWith(Site, StringComparison.OrdinalIgnoreCase)
            && !trimmed.StartsWith("https://www.sp-mod.com", StringComparison.OrdinalIgnoreCase))
        {
            id = 0;
            return false;
        }

        slug = match.Groups[2].Value;
        return true;
    }
}
