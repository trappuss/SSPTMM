using System.Text.Json;
using TCFModManager.Core.Models;

namespace TCFModManager.Core.Services;

// 
// Persists the full mod catalog fetched by ModCacheService to disk, so it doesn't need to be
// re-fetched on every launch.
// 
public sealed class ModCacheStore
{
    // Bump if Mod's shape changes in a way that makes an old cache file unsafe to trust.
    // A mismatched version is treated as "no cache".
    //
    // 2: Mod.EndorsementsCount added. Nothing here expires a cache on age, so a v1 file would keep
    //    being served indefinitely with the new field absent - every mod would read as 0
    //    endorsements and the "Most endorsed" sort would look broken rather than empty.
    // 3: ModVersionSummary.FikaCompatibility added (1.4.5) - without it every mod not flagged
    //    compatible would read as unknown, and the "Fika incompatible" filter would show nothing.
    // 4: ModVersionSummary.Builds added (1.4.13) - without it a dependency would be installed from the
    //    version's first file, whichever SPT that is for.
    private const int SchemaVersion = 4;

    private readonly string _filePath;

    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    public ModCacheStore()
    {
        // Stored in the Data\ folder next to the exe; not migrated from the legacy
        // %LocalAppData% location since this file is a rebuildable cache.
        _filePath = Path.Combine(AppPaths.DataDirectory, "mod_cache.json");
    }

    public sealed class CachedCatalog
    {
        public int SchemaVersion { get; set; }
        public DateTimeOffset FetchedAt { get; set; }
        public List<Mod> Mods { get; set; } = [];
    }

    public CachedCatalog? Load()
    {
        if (!File.Exists(_filePath)) return null;

        try
        {
            //
            // Read as the UTF-8 it is stored in, not through a string: the file is a few megabytes,
            // and a string of it is twice that in UTF-16 which the parser then turns back into
            // UTF-8. Measured on a 2.7 MB catalog (1,424 mods): 29 ms and 14 MB before, 8 ms and 6 MB
            // after. A byte order mark is stepped over by hand because the parser, given bytes,
            // reads one as a syntax error; Save never writes one.
            //
            ReadOnlySpan<byte> utf8 = File.ReadAllBytes(_filePath);
            if (utf8.StartsWith(Utf8ByteOrderMark)) utf8 = utf8[Utf8ByteOrderMark.Length..];

            CachedCatalog? data;
            try
            {
                data = JsonSerializer.Deserialize<CachedCatalog>(utf8);
            }
            catch (JsonException)
            {
                // Not UTF-8 after all - a copy saved from an editor as UTF-16, say. Read the way
                // it always was, which works the encoding out; a file that is simply damaged
                // fails again here and is no cache, as before.
                data = JsonSerializer.Deserialize<CachedCatalog>(File.ReadAllText(_filePath));
            }

            if (data is null || data.SchemaVersion != SchemaVersion || data.Mods.Count == 0) return null;
            return data;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Corrupt, incompatible or unreadable right now - fall back to a live fetch.
            return null;
        }
    }

    // Fork (1.4.9): fetchedAt is when the whole list was read from sp-mod.com - not when the file
    // was written. A few listings patched into a list from this morning leave it this morning's:
    // stamped "now", it counted as just fetched, and the next start did not read sp-mod.com again.
    public void Save(IReadOnlyList<Mod> mods, DateTimeOffset? fetchedAt = null)
    {
        try
        {
            var data = new CachedCatalog
            {
                SchemaVersion = SchemaVersion,
                FetchedAt = fetchedAt ?? DateTimeOffset.UtcNow,
                // As listed: a version added for this install's SPT is this session's, asked for
                // again from the answers kept beside this file (OlderSptVersions).
                Mods = [.. mods.Select(m => m.AsListed())],
            };
            // The same bytes WriteText made of the string, without the string in between.
            SafeFile.WriteBytes(_filePath, JsonSerializer.SerializeToUtf8Bytes(data));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A failed cache write just means the next launch does a full live fetch again. (Invalid
            // operation: a version was added to a listing while it was being written out.)
        }
    }
}
