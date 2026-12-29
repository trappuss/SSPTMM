using System.Net;
using System.Text;
using TCFModManager.Core.Services;
using TCFModManager.Core.SpModApi;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork (1.5.3): sp-mod.com's half-hour limit, which left SSPTMM at "0 mods loaded" for as long.
public class ForkRateLimitTests
{
    private sealed class Site(params string?[] retryAfter) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        // Refused with each wait in turn, then answered.
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var wait = Requests < retryAfter.Length ? retryAfter[Requests] : null;
            Requests++;
            var response = new HttpResponseMessage(wait is null ? HttpStatusCode.OK : HttpStatusCode.TooManyRequests)
            {
                // Cloudflare's own answer is plain text, not the API's JSON.
                Content = new StringContent(wait is null ? """{"success":true,"data":[]}""" : "error code: 1015", Encoding.UTF8, "text/plain"),
            };
            if (wait is not null) response.Headers.TryAddWithoutValidation("Retry-After", wait);
            return Task.FromResult(response);
        }
    }

    private static SpModApiClient Client(Site site) => new(new HttpClient(site));

    [Fact]
    public async Task A_long_limit_ends_the_load_and_nothing_more_is_sent()
    {
        var site = new Site("1793");
        using var client = Client(site);

        var mods = await Assert.ThrowsAsync<SpModApiRateLimitedException>(
            () => new ModCacheService(client).FetchAllAsync().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(mods.IsLong);
        Assert.Equal(TimeSpan.FromSeconds(1793), mods.RetryAfter);

        var addons = await Assert.ThrowsAsync<SpModApiRateLimitedException>(
            () => new AddonCacheService(client).FetchAllAsync().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.InRange(addons.RetryAfter!.Value.TotalSeconds, 1700, 1793);
        Assert.Equal(1, site.Requests);
    }

    [Fact]
    public async Task A_short_limit_is_waited_out()
    {
        var site = new Site("1");
        using var client = Client(site);

        Assert.Empty(await new ModCacheService(client).FetchAllAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal(2, site.Requests);
    }

    [Fact]
    public async Task A_date_that_has_passed_is_no_long_wait()
    {
        var site = new Site("Fri, 25 Dec 2020 10:00:00 GMT");
        using var client = Client(site);

        Assert.Empty(await new ModCacheService(client).FetchAllAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal(2, site.Requests);
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    // Answers every request with one response made by the test.
    private sealed class Answers(Func<int, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(++Requests));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body, string? cacheControl = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (cacheControl is not null) response.Headers.TryAddWithoutValidation("Cache-Control", cacheControl);
        return response;
    }

    private const string Empty = """{"success":true,"data":[]}""";

    [Fact]
    public void No_minute_holds_more_than_its_share()
    {
        var limits = new SpModApiLimits();
        for (var i = 0; i < SpModApiLimits.BackgroundPerMinute; i++)
            Assert.Equal(TimeSpan.Zero, limits.TakeTurn(true, Now.AddMilliseconds(i)));

        // The background waits; what the user asks for still goes, up to its own share.
        Assert.True(limits.TakeTurn(true, Now.AddSeconds(1)) > TimeSpan.FromSeconds(58));
        for (var i = SpModApiLimits.BackgroundPerMinute; i < SpModApiLimits.PerMinute; i++)
            Assert.Equal(TimeSpan.Zero, limits.TakeTurn(false, Now.AddSeconds(2)));
        Assert.True(limits.TakeTurn(false, Now.AddSeconds(3)) > TimeSpan.Zero);

        Assert.Equal(TimeSpan.Zero, limits.TakeTurn(false, Now.AddSeconds(61)));
    }

    [Fact]
    public void The_days_count_and_a_pause_outlive_a_restart()
    {
        var folder = Directory.CreateTempSubdirectory("limits");
        try
        {
            var path = Path.Combine(folder.FullName, "limits.json");
            var limits = new SpModApiLimits(path);
            for (var i = 0; i < SpModApiLimits.BackgroundPerDay; i++) limits.CountReachedServer(Now);
            limits.PauseFor(TimeSpan.FromHours(1), Now);

            var again = new SpModApiLimits(path);
            Assert.Equal(TimeSpan.FromMinutes(50), again.PauseLeft(Now.AddMinutes(10)));
            Assert.True(again.BackgroundSpent(Now.AddHours(23)));
            Assert.False(again.BackgroundSpent(Now.AddHours(26)));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task An_answer_is_reused_for_as_long_as_the_site_says()
    {
        var site = new Answers(_ => Json(HttpStatusCode.OK, Empty, "public, max-age=900"));
        using var client = new SpModApiClient(new HttpClient(site));

        await client.GetModsAsync(new ModsQuery { Page = 1 });
        await client.GetModsAsync(new ModsQuery { Page = 1 });
        Assert.Equal(1, site.Requests);

        await client.GetModsAsync(new ModsQuery { Page = 2 });
        Assert.Equal(2, site.Requests);
    }

    [Fact]
    public async Task An_answer_without_a_lifetime_is_asked_for_again()
    {
        var site = new Answers(_ => Json(HttpStatusCode.OK, Empty));
        using var client = new SpModApiClient(new HttpClient(site));

        await client.GetModsAsync(new ModsQuery());
        await client.GetModsAsync(new ModsQuery());
        Assert.Equal(2, site.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_refusal_that_names_no_time_stops_everything_for_an_hour(HttpStatusCode status)
    {
        var site = new Answers(_ => new HttpResponseMessage(status) { Content = new StringContent("<html>blocked</html>") });
        using var client = new SpModApiClient(new HttpClient(site));

        var refused = await Assert.ThrowsAsync<SpModApiRateLimitedException>(() => client.GetModsAsync(new ModsQuery()));
        Assert.Equal(SpModApiLimits.Pause, refused.RetryAfter);
        await Assert.ThrowsAsync<SpModApiRateLimitedException>(() => client.GetModsAsync(new ModsQuery { Page = 2 }));
        Assert.Equal(1, site.Requests);
    }

    [Fact]
    public async Task One_refusal_about_a_single_mod_is_not_a_ban()
    {
        var site = new Answers(_ => Json(HttpStatusCode.Forbidden, """{"success":false,"code":"FORBIDDEN","message":"No."}"""));
        using var client = new SpModApiClient(new HttpClient(site));

        var first = await Assert.ThrowsAsync<SpModApiException>(() => client.GetModAsync("1"));
        Assert.Equal(HttpStatusCode.Forbidden, first.StatusCode);
        await Assert.ThrowsAsync<SpModApiException>(() => client.GetModAsync("2"));
        await Assert.ThrowsAsync<SpModApiRateLimitedException>(() => client.GetModAsync("3"));
        Assert.Equal(3, site.Requests);
    }

    [Fact]
    public async Task With_the_days_share_used_the_background_stops_and_the_user_does_not()
    {
        var folder = Directory.CreateTempSubdirectory("limits");
        try
        {
            var path = Path.Combine(folder.FullName, "limits.json");
            var used = new SpModApiLimits(path);
            for (var i = 0; i < SpModApiLimits.BackgroundPerDay; i++) used.CountReachedServer(DateTimeOffset.UtcNow);
            used.Flush();

            var site = new Answers(_ => Json(HttpStatusCode.OK, Empty));
            using var client = new SpModApiClient(new HttpClient(site), new SpModApiOptions { LimitsFile = path });

            using (SpModApiClient.Background())
                await Assert.ThrowsAsync<SpModApiRateLimitedException>(() => client.GetModsAsync(new ModsQuery()));
            Assert.Equal(0, site.Requests);

            await client.GetModsAsync(new ModsQuery());
            Assert.Equal(1, site.Requests);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Only_what_reached_the_server_counts_towards_the_day()
    {
        var folder = Directory.CreateTempSubdirectory("limits");
        try
        {
            var path = Path.Combine(folder.FullName, "limits.json");
            var site = new Answers(n =>
            {
                var response = Json(HttpStatusCode.OK, Empty);
                response.Headers.TryAddWithoutValidation("cf-cache-status", n == 1 ? "HIT" : "MISS");
                return response;
            });
            using var client = new SpModApiClient(new HttpClient(site), new SpModApiOptions { LimitsFile = path });
            for (var page = 1; page <= 3; page++) await client.GetModsAsync(new ModsQuery { Page = page });
            client.SaveLimits();

            Assert.Equal(2, new SpModApiLimits(path).Today(DateTimeOffset.UtcNow));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
