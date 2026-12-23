using System.Text.RegularExpressions;
using TCFModManager.Core.Services;
using Xunit;

namespace TCFModManager.Core.Tests;

// Fork (1.5.2): the Workshop (Experimental) tab - what its page may ask for, and what its script may do.
public class ForkWorkshopSiteTests
{
    [Theory]
    [InlineData("https://sp-mod.com/mod/791/sain", 791)]
    [InlineData("https://sp-mod.com/mod/791/sain#comments", 791)]
    [InlineData("https://sp-mod.com/mod/791", 791)]
    [InlineData("https://sp-mod.com/mod/download/791/sain/1.0.0", null)]
    [InlineData("https://sp-mod.com/mods", null)]
    [InlineData("https://sp-mod.com/addon/12/x", null)]
    [InlineData("https://sp-mod.com/mod/0/x", null)]
    [InlineData("http://sp-mod.com/mod/791/sain", null)]
    [InlineData("https://sp-mod.com.example/mod/791/sain", null)]
    [InlineData("https://sp-mod.com@evil.example/mod/791/sain", null)]
    [InlineData("nonsense", null)]
    [InlineData(null, null)]
    public void A_mods_page_is_known_by_its_address(string? url, int? id) => Assert.Equal(id, WorkshopSite.ModIdOf(url));

    [Theory]
    [InlineData("https://sp-mod.com/", true)]
    [InlineData("https://sp-mod.com/login", true)]
    [InlineData("https://sp-mod.com/mod/791/sain", true)]
    [InlineData("https://discord.com/oauth2/authorize?client_id=1", true)]
    [InlineData("https://discord.com/channels/1", false)]
    [InlineData("https://sp-mod.com/mod/download/791/sain/1.0.0", false)]
    [InlineData("https://sp-mod.com/addon/download/12/x/1.0.0", false)]
    [InlineData("https://github.com/x/y", false)]
    [InlineData("file:///C:/Windows/notepad.exe", false)]
    [InlineData("steam://run/1", false)]
    public void Only_the_sites_pages_open_in_the_tab(string url, bool here) => Assert.Equal(here, WorkshopSite.ShowsHere(url));

    [Fact]
    public void Discords_page_is_shown_but_not_listened_to() => Assert.False(WorkshopSite.IsTrusted("https://discord.com/login"));

    [Fact]
    public void A_click_names_one_mod()
    {
        var request = WorkshopSite.Parse("""{"key":"k","action":"subscribe","ids":[791]}""", "k");
        Assert.Equal(WorkshopSiteAction.Subscribe, request!.Action);
        Assert.Equal([791], request.Ids);

        Assert.Equal([1, 2], WorkshopSite.Parse("""{"key":"k","action":"states","ids":[1,2,2]}""", "k")!.Ids);
    }

    [Theory]
    [InlineData("""{"key":"k","action":"subscribe","ids":[1,2]}""")]
    [InlineData("""{"key":"k","action":"subscribe","ids":[]}""")]
    [InlineData("""{"key":"k","action":"subscribe","ids":["1"]}""")]
    [InlineData("""{"key":"k","action":"subscribe","ids":[-1]}""")]
    [InlineData("""{"key":"k","action":"subscribe","ids":[1.5]}""")]
    [InlineData("""{"key":"k","action":"remove","ids":[1]}""")]
    [InlineData("""{"key":"k","action":"unsubscribe","ids":[1,2]}""")]
    [InlineData("""{"key":"k","action":"unsubscribe","of":"addon","ids":[1]}""")]
    [InlineData("""{"key":"k","action":"version","ids":[1]}""")]
    [InlineData("""{"key":"k","action":"version","ids":[1,2,3]}""")]
    [InlineData("""{"key":"k","action":"away","ids":[1]}""")]
    [InlineData("""{"key":"k","action":"quick","ids":[]}""")]
    [InlineData("""{"key":"k","action":"install","url":"https://evil.example/x.zip"}""")]
    [InlineData("""["subscribe",1]""")]
    [InlineData("""{"key":"k","action":""")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_is_ignored(string? json) => Assert.Null(WorkshopSite.Parse(json, "k"));

    // The site's own scripts can send messages too. Without the key they get no answer.
    [Theory]
    [InlineData("""{"action":"subscribe","ids":[791]}""")]
    [InlineData("""{"key":"","action":"subscribe","ids":[791]}""")]
    [InlineData("""{"key":1,"action":"states","ids":[791]}""")]
    [InlineData("""{"key":"K","action":"states","ids":[791]}""")]
    public void Only_the_script_with_the_key_is_answered(string json) => Assert.Null(WorkshopSite.Parse(json, "k"));

    [Fact]
    public void A_version_is_the_mods_number_then_its_own()
    {
        // Counted apart on the site, so the two can be the same number.
        Assert.Equal([7, 7], WorkshopSite.Parse("""{"key":"k","action":"version","ids":[7,7]}""", "k")!.Ids);
        Assert.Equal([3, 1, 2, 3], WorkshopSite.Parse("""{"key":"k","action":"quick","ids":[3,1,2,3]}""", "k")!.Ids);
        Assert.Equal(WorkshopSiteAction.Away, WorkshopSite.Parse("""{"key":"k","action":"away","ids":[]}""", "k")!.Action);
    }

    [Fact]
    public void Addons_are_told_from_mods()
    {
        Assert.True(WorkshopSite.Parse("""{"key":"k","action":"subscribe","of":"addon","ids":[5]}""", "k")!.OfAddons);
        Assert.False(WorkshopSite.Parse("""{"key":"k","action":"subscribe","of":"mod","ids":[5]}""", "k")!.OfAddons);
        Assert.Equal(12, WorkshopSite.AddonIdOf("https://sp-mod.com/addon/12/x"));
        Assert.Equal(9, WorkshopSite.AuthorIdOf("https://sp-mod.com/user/9/someone"));
        Assert.Null(WorkshopSite.AuthorIdOf("https://sp-mod.com/mod/9/x"));
    }

    [Theory]
    [InlineData(null, null, "https://sp-mod.com/mods?perPage=24")]
    [InlineData("created", null, "https://sp-mod.com/mods?perPage=24&order=created")]
    [InlineData("endorsed", "4.1.6", "https://sp-mod.com/mods?perPage=24&order=endorsed&versions%5B0%5D=4.1.6")]
    [InlineData("endorsed", "4.1.6&x=1", "https://sp-mod.com/mods?perPage=24&order=endorsed")]
    public void Browse_asks_for_the_mods_of_your_SPT(string? order, string? spt, string address)
    {
        Assert.Equal(address, WorkshopSite.ModsFor(order, spt));
        Assert.True(WorkshopSite.ShowsHere(address));
    }

    [Theory]
    [InlineData("https://sp-mod.com/mods?order=updated&page=5&category=weapons", "https://sp-mod.com/mods?order=updated&category=weapons")]
    [InlineData("https://sp-mod.com/mods?page=2", "https://sp-mod.com/mods")]
    [InlineData("https://sp-mod.com/mod/5/x", null)]
    [InlineData("https://sp-mod.com/login", null)]
    [InlineData("https://elsewhere.example/mods?order=updated", null)]
    public void Browse_comes_back_with_its_filters_from_the_first_page(string address, string? list) =>
        Assert.Equal(list, WorkshopSite.ListOf(address));

    [Fact]
    public void A_mod_can_be_asked_about_one_at_a_time()
    {
        Assert.Equal(WorkshopSiteAction.About, WorkshopSite.Parse("""{"key":"k","action":"about","of":"mod","ids":[7]}""", "k")?.Action);
        Assert.Null(WorkshopSite.Parse("""{"key":"k","action":"about","of":"mod","ids":[7,8]}""", "k"));
        Assert.Null(WorkshopSite.Parse("""{"key":"k","action":"about","of":"addon","ids":[7]}""", "k"));
    }

    [Fact]
    public void Too_many_mods_at_once_are_ignored()
    {
        static string Asking(int count) => $$"""{"key":"k","action":"states","ids":[{{string.Join(',', Enumerable.Range(1, count))}}]}""";
        Assert.NotNull(WorkshopSite.Parse(Asking(WorkshopSite.MostIds), "k"));
        Assert.Null(WorkshopSite.Parse(Asking(WorkshopSite.MostIds + 1), "k"));
    }

    // The script requests nothing and reads no text off a page: sp-mod.com's terms allow no scraping.
    [Fact]
    public void The_script_requests_nothing_and_reads_no_text()
    {
        var script = Asset("site.js");
        Assert.DoesNotMatch(new Regex(@"fetch\s*\(|XMLHttpRequest|sendBeacon|WebSocket|EventSource|new Image|\bimport\b|\.src\s*=|cookie|localStorage", RegexOptions.IgnoreCase), script);
        Assert.DoesNotMatch(new Regex(@"innerText|innerHTML|outerHTML|nodeValue|=\s*[\w.]+\.textContent|\$wire|Livewire", RegexOptions.IgnoreCase), script);
        Assert.Contains("event.isTrusted", script);
        Assert.DoesNotMatch(new Regex(@"url\s*\(|@import", RegexOptions.IgnoreCase), Asset("site.css"));
    }

    [Fact]
    public void The_script_has_the_places_its_words_and_colours_go()
    {
        Assert.Single(Regex.Matches(Asset("site.js"), Regex.Escape("/*WORDS*/{}")));
        Assert.Single(Regex.Matches(Asset("site.js"), Regex.Escape("/*CSS*/''")));
        Assert.Single(Regex.Matches(Asset("site.js"), Regex.Escape("/*KEY*/''")));
    }

    private static string Asset(string name)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "TCFModManager.App"))) root = root.Parent;
        return File.ReadAllText(Path.Combine(root!.FullName, "src", "TCFModManager.App", "Assets", "WorkshopSite", name));
    }
}
