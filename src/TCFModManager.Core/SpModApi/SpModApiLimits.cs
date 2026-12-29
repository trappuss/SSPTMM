using System.Text.Json;
using TCFModManager.Core.Services;

namespace TCFModManager.Core.SpModApi;

//
// Fork (1.5.3): keeps SSPTMM inside the limits sp-mod.com published in December 2026, per IP address
// and for the whole API together: more than 100 requests in a minute is a pause of an hour, and more
// than 2500 in 24 hours that reach its server (Cloudflare's own answers are free) is a ban.
//
// What the user is waiting for may use most of that. What SSPTMM asks by itself - badges, the list
// read again, versions for an older SPT - keeps to less, so it is never what uses the limit up.
//
public sealed class SpModApiLimits
{
    // HUNCH, both: room under 100 for the site's own pages and a second program on the same connection.
    public const int PerMinute = 80;
    public const int BackgroundPerMinute = 40;

    // HUNCH: past this many in 24 hours nothing is asked in the background, which leaves 1000 for the user.
    public const int BackgroundPerDay = 1500;

    // How long a refusal that names no time counts for: what sp-mod.com says its pause lasts.
    public static readonly TimeSpan Pause = TimeSpan.FromHours(1);

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(30);

    private readonly Lock _lock = new();
    private readonly Queue<DateTimeOffset> _sent = new();
    private readonly string? _path;
    private readonly State _state;
    private DateTimeOffset _savedAt;

    // path: where the day's count and a pause are kept between starts; null keeps them in memory only.
    public SpModApiLimits(string? path = null)
    {
        _path = path;
        _state = Load(path);
    }

    private sealed class State
    {
        public DateTimeOffset PausedUntil { get; set; }

        // Requests that reached sp-mod.com's server, by hour (hours since 1970).
        public Dictionary<long, int> Hours { get; set; } = [];
    }

    // How long until anything may be asked again; zero or less when there is no pause.
    public TimeSpan PauseLeft(DateTimeOffset now)
    {
        lock (_lock)
        {
            // A clock that was ahead and put right must not leave a pause of days behind.
            var left = _state.PausedUntil - now;
            return left > TimeSpan.FromDays(1) ? Pause : left;
        }
    }

    public void PauseFor(TimeSpan wait, DateTimeOffset now)
    {
        lock (_lock)
        {
            _state.PausedUntil = now + wait;
            Save(now);
        }
    }

    // Takes a turn and answers zero, or answers how long to wait before asking for one again.
    public TimeSpan TakeTurn(bool background, DateTimeOffset now)
    {
        lock (_lock)
        {
            while (_sent.TryPeek(out var first) && (now - first >= Minute || first > now)) _sent.Dequeue();

            var allowed = background ? BackgroundPerMinute : PerMinute;
            if (_sent.Count >= allowed)
            {
                var wait = _sent.ElementAt(_sent.Count - allowed) + Minute - now;
                return wait > TimeSpan.FromMilliseconds(50) ? wait : TimeSpan.FromMilliseconds(50);
            }

            _sent.Enqueue(now);
            return TimeSpan.Zero;
        }
    }

    public bool BackgroundSpent(DateTimeOffset now) => Today(now) >= BackgroundPerDay;

    // Requests that reached the server in the last 24 hours, rounded up to whole hours.
    public int Today(DateTimeOffset now)
    {
        lock (_lock)
        {
            var hour = HourOf(now);
            return _state.Hours.Where(h => h.Key >= hour - 24 && h.Key <= hour).Sum(h => h.Value);
        }
    }

    public void CountReachedServer(DateTimeOffset now)
    {
        lock (_lock)
        {
            var hour = HourOf(now);
            _state.Hours[hour] = _state.Hours.GetValueOrDefault(hour) + 1;
            foreach (var old in _state.Hours.Keys.Where(h => h < hour - 24 || h > hour).ToList()) _state.Hours.Remove(old);

            if ((now - _savedAt).Duration() >= SaveEvery) Save(now);
        }
    }

    // Writes what the last half minute added. Called when the app closes.
    public void Flush()
    {
        lock (_lock) Save(DateTimeOffset.UtcNow);
    }

    private static long HourOf(DateTimeOffset at) => at.ToUnixTimeSeconds() / 3600;

    private static State Load(string? path)
    {
        try
        {
            if (path is null || !File.Exists(path)) return new State();
            var state = JsonSerializer.Deserialize<State>(File.ReadAllBytes(path)) ?? new State();
            state.Hours ??= [];
            return state;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new State();
        }
    }

    private void Save(DateTimeOffset now)
    {
        _savedAt = now;
        if (_path is null) return;

        try
        {
            SafeFile.WriteBytes(_path, JsonSerializer.SerializeToUtf8Bytes(_state));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppLog.Debug("SpModApi", $"couldn't keep the request count: {ex.Message}");
        }
    }
}
