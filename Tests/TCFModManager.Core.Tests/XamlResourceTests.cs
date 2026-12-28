using System.Text.RegularExpressions;
using Xunit;

namespace TCFModManager.Core.Tests;

//
// Fork (1.5.3): every {StaticResource} a page names exists. The compiler does not look, and a name
// that is wrong only fails when the page is opened: Options could not be, for one converter's name.
//
public class XamlResourceTests
{
    // Not in this project's XAML: WPF UI's own, and the ones Motion sets from code.
    private static readonly string[] Elsewhere = ["DefaultToolTipStyle", "CardLiftOffset", "CardLiftDuration"];

    [Fact]
    public void EveryStaticResourceNamedIsDefined()
    {
        var files = AppSource.Files(".xaml").ToDictionary(
            f => f,
            f => Regex.Replace(File.ReadAllText(f), "<!--.*?-->", "", RegexOptions.Singleline));

        var themes = Path.DirectorySeparatorChar + "Themes" + Path.DirectorySeparatorChar;
        var shared = files
            .Where(f => f.Key.Contains(themes) || Path.GetFileName(f.Key) == "App.xaml")
            .SelectMany(f => Keys(f.Value))
            .Concat(Elsewhere)
            .ToHashSet();

        Assert.NotEmpty(shared);

        var missing = files.SelectMany(f =>
        {
            var own = Keys(f.Value).ToHashSet();
            return Regex.Matches(f.Value, @"\{StaticResource\s+(?:ResourceKey=)?([\w.]+)")
                .Select(m => m.Groups[1].Value)
                .Where(k => !own.Contains(k) && !shared.Contains(k))
                .Distinct()
                .Select(k => $"{Path.GetFileName(f.Key)}: {k}");
        }).ToList();

        Assert.Empty(missing);
    }

    private static IEnumerable<string> Keys(string xaml) =>
        Regex.Matches(xaml, "x:Key=\"([^\"{]+)\"").Select(m => m.Groups[1].Value);
}
