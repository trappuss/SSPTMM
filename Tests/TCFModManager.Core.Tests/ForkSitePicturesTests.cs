using Xunit;
using TCFModManager.Core.Services;

namespace TCFModManager.Core.Tests;

// Fork (1.5.1): pictures on sp-mod.com are for its own website, so none is loaded.
public class ForkSitePicturesTests
{
    [Theory]
    [InlineData("https://files.sp-mod.com/mods/1119.png", true, true)]
    [InlineData("https://FILES.SP-MOD.COM/addons/a.png", true, true)]
    [InlineData("  https://files.sp-mod.com/mod-lists/a.png ", true, false)]
    [InlineData("https://sp-mod.com/images/a.png", true, false)]
    [InlineData("https://files.sp-mod.com./mods/a.png", true, true)]
    [InlineData("http://files.sp-mod.com:443/mods/a.png", true, true)]
    [InlineData("https://sp-mod.com.example.com/mods/a.png", false, false)]
    [InlineData("https://notsp-mod.com/mods/a.png", false, false)]
    [InlineData("https://i.ytimg.com/vi/x/hqdefault.jpg", false, false)]
    [InlineData("a.png", false, false)]
    [InlineData(null, false, false)]
    public void Knows_which_pictures_are_the_sites(string? url, bool sites, bool modPicture)
    {
        Assert.Equal(sites, SitePictures.IsSites(url));
        Assert.Equal(modPicture, SitePictures.IsModPicture(url));
        if (sites || url is null) Assert.Null(SitePictures.Loadable(url));
        else Assert.Equal(url, SitePictures.Loadable(url));
    }

    [Fact]
    public void A_mod_keeps_its_tile()
    {
        const string Url = "https://files.sp-mod.com/mods/1119.png";
        Assert.Equal(SitePictures.TileOf(Url, 18), SitePictures.TileOf(Url, 18));
        Assert.All(Enumerable.Range(0, 500), i => Assert.InRange(SitePictures.TileOf(Url + i, 18), 0, 17));
        Assert.Equal(18, Enumerable.Range(0, 500).Select(i => SitePictures.TileOf(Url + i, 18)).Distinct().Count());
    }

    // No source file sets a Referer: sp-mod.com took SSPTMM down for making one up.
    [Fact]
    public void Nothing_sets_a_referrer() =>
        Assert.Empty(SourcesWith(@"Headers\s*\.\s*Referrer|""Referer"""));

    // Its terms allow no reading of its website's pages. Only Workshop (Experimental) puts a script on
    // one, to restyle it and add buttons - see ForkWorkshopSiteTests for what that may do.
    [Fact]
    public void No_website_page_is_read_and_only_one_tab_changes_one()
    {
        Assert.Empty(SourcesWith("ExecuteScript|AddHostObjectToScript|livewire|SpModListsClient"));
        Assert.Equal(["WorkshopSitePage.xaml.cs"], SourcesWith("AddScriptToExecute").Select(Path.GetFileName));
    }

    private static List<string> SourcesWith(string pattern)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "TCFModManager.App"))) root = root.Parent;
        Assert.NotNull(root);

        var separator = Path.DirectorySeparatorChar;
        var wanted = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return Directory.EnumerateFiles(Path.Combine(root!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}") && wanted.IsMatch(File.ReadAllText(f)))
            .ToList();
    }

    private sealed class Redirects(Dictionary<string, string> to) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Asked.Add(url);
            Assert.Null(request.Headers.Referrer);
            if (!to.TryGetValue(url, out var next)) return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("picture") });

            var response = new HttpResponseMessage(System.Net.HttpStatusCode.Found);
            response.Headers.Location = new Uri(next, UriKind.RelativeOrAbsolute);
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task A_redirect_to_the_site_is_not_followed_and_others_are()
    {
        var hosts = new Redirects(new()
        {
            ["https://a.example/x"] = "/y",
            ["https://a.example/y"] = "https://files.sp-mod.com/mods/1.png",
            ["https://b.example/x"] = "https://c.example/z",
            ["https://loop.example/"] = "https://loop.example/",
            ["https://d.example/x"] = "http://d.example/x",
        });
        using var http = new HttpClient(new PictureHandler(hosts));

        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetByteArrayAsync("https://a.example/x"));
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetByteArrayAsync("https://files.sp-mod.com/mods/1.png"));
        Assert.Equal("picture", await http.GetStringAsync("https://b.example/x"));
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetByteArrayAsync("https://loop.example/"));
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetByteArrayAsync("https://d.example/x"));

        Assert.DoesNotContain(hosts.Asked, u => u.Contains("sp-mod.com"));
        Assert.DoesNotContain("http://d.example/x", hosts.Asked);
    }
}
