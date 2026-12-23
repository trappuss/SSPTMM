using TCFModManager.Core.SpModLists;
using Xunit;

namespace TCFModManager.Core.Tests;

public class SpModListAddressTests
{
    [Theory]
    [InlineData("https://sp-mod.com/list/126737/spt4013-mo2", 126737, "spt4013-mo2")]
    [InlineData("sp-mod.com/list/126737/spt4013-mo2/", 126737, "spt4013-mo2")]
    [InlineData("https://sp-mod.com/list/126737/spt4013-mo2?tab=comments", 126737, "spt4013-mo2")]
    [InlineData("  https://www.sp-mod.com/list/5/a-b_c  ", 5, "a-b_c")]
    public void A_pasted_list_address_is_read(string text, int id, string slug)
    {
        Assert.True(SpModListAddress.TryParse(text, out var readId, out var readSlug));
        Assert.Equal(id, readId);
        Assert.Equal(slug, readSlug);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://sp-mod.com/list/126737")]
    [InlineData("https://example.com/list/126737/spt4013-mo2")]
    [InlineData("https://sp-mod.com/mod/902/bigbrain")]
    public void Anything_else_is_not_a_list_address(string text)
    {
        Assert.False(SpModListAddress.TryParse(text, out _, out _));
    }
}
