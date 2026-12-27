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
}
