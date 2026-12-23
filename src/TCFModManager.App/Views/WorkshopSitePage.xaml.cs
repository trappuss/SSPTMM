using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using TCFModManager.App.Localization;
using TCFModManager.App.Services;
using TCFModManager.App.ViewModels;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;

namespace TCFModManager.App.Views;

//
// Fork (1.5.2): Workshop (Experimental) - sp-mod.com itself, opened as any browser opens it, with a
// stylesheet and a script of SSPTMM's on it (Assets\WorkshopSite). The site loads its own pages and
// pictures; SSPTMM requests nothing from it here and reads nothing off it but the mod numbers in its
// links, which is what its buttons need. Subscribing goes through the API's catalog like everywhere
// else - see WorkshopSite in Core for what a page may ask.
//
public partial class WorkshopSitePage : Page
{
    private WebView2? _browser;
    private Task? _starting;
    private string? _scriptId;
    private string _address = WorkshopSite.Mods;

    public WorkshopSitePage()
    {
        InitializeComponent();

        // One page for as long as the app runs (its navigation entry keeps it), so nothing to undo.
        AppServices.Browse.InstalledIndexChanged += (_, _) => TellChanged();
        InstalledViewModel.ModsMoved += (_, _) => TellChanged();
        Look.AppLook.Changed += async (_, _) => await RestyleAsync();
        PageCovers.Changed += (_, _) => ShowBrowser();
        SyncStrip();
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            ShowBrowser();
            await (_starting ??= StartAsync());
        }
        catch (Exception ex)
        {
            // An event handler has nowhere to throw to.
            AppLog.Warn("WorkshopSite", $"the page could not be opened: {ex.Message}");
            ShowFallback();
        }
    }

    private async Task StartAsync()
    {
        if (!WebViews.IsAvailable)
        {
            ShowFallback();
            return;
        }

        var browser = new WebView2 { DefaultBackgroundColor = Look.AppLook.DrawingColorFor(0xFF1B2838) };
        BrowserHost.Child = browser;
        if (!await WebViews.InitializeAsync(browser))
        {
            ShowFallback();
            return;
        }

        _browser = browser;
        var core = browser.CoreWebView2;
        core.NavigationStarting += (_, e) =>
        {
            if (e.Uri == "about:blank" || WorkshopSite.ShowsHere(e.Uri)) return;

            e.Cancel = true;
            OpenOutside(e.Uri);
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (WorkshopSite.ShowsHere(e.Uri)) core.Navigate(e.Uri);
            else OpenOutside(e.Uri);
        };
        core.SourceChanged += (_, _) =>
        {
            _address = core.Source;
            MessageText.Text = string.Empty;
            SyncStrip();
        };
        core.HistoryChanged += (_, _) => SyncStrip();
        core.WebMessageReceived += async (_, e) => await AnswerAsync(e);

        _scriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildScript());
        core.Navigate(_address);
    }

    // Only to a web address: a page cannot start another program with one of its own.
    private static void OpenOutside(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            MarkupActions.OpenInBrowser(address);
    }

    // ------------------------------------------------------------------ the page's buttons

    private async Task AnswerAsync(CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            if (!WorkshopSite.IsTrusted(e.Source) || WorkshopSite.Parse(e.WebMessageAsJson) is not { } request) return;

            await AppServices.ModCache.EnsureLoadedAsync();
            await AppServices.Browse.EnsureInstalledIndexAsync();

            if (request.Action == WorkshopSiteAction.States)
            {
                TellStates(request.ModIds);
                return;
            }

            var id = request.ModIds[0];
            if (Find(id) is { } mod)
            {
                var said = request.Action switch
                {
                    WorkshopSiteAction.Subscribe when !ModActions.IsSubscribed(mod) => await SubscribeAsync(mod, WorkshopSite.ModIdOf(e.Source) == id),
                    WorkshopSiteAction.Update => await UpdateAsync(mod),
                    WorkshopSiteAction.Open => await ModActions.OpenAsync(mod),
                    _ => null,
                };
                if (!string.IsNullOrWhiteSpace(said)) MessageText.Text = said;
            }

            TellStates([id]);
        }
        catch (Exception ex)
        {
            AppLog.Warn("WorkshopSite", $"a button on the page: {ex.Message}");
            MessageText.Text = ex.Message;
        }
    }

    // On the mod's own page there is no asking for that page to be read first: it is the one on screen.
    private static async Task<string?> SubscribeAsync(Mod mod, bool onItsPage)
    {
        if (!onItsPage) return await ModActions.SubscribeAsync(mod);

        await AppServices.Browse.SubscribeFromItemPageAsync(AppServices.Browse.BuildCard(mod));
        return AppServices.Browse.StatusMessage;
    }

    private static async Task<string?> UpdateAsync(Mod mod)
    {
        await ModActions.UpdateAsync(mod);
        return null;
    }

    private static Mod? Find(int id) => AppServices.Browse.Catalog.FirstOrDefault(m => m.Id == id);

    // "hidden" for one the catalog does not have: this app's own listing, or one taken down.
    private void TellStates(IReadOnlyList<int> ids)
    {
        var states = ids.ToDictionary(Key, _ => "hidden");
        var wanted = ids.ToHashSet();
        foreach (var mod in AppServices.Browse.Catalog.Where(m => wanted.Contains(m.Id)))
            states[Key(mod.Id)] = ModActions.CanUpdate(mod) ? "update" : ModActions.IsSubscribed(mod) ? "subscribed" : "none";

        Tell(new { kind = "states", states });

        static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
    }

    private void TellChanged() => Dispatcher.BeginInvoke(() => Tell(new { kind = "changed" }));

    // Only to sp-mod.com's own pages: which mods are installed is nobody else's business.
    private void Tell(object message)
    {
        try
        {
            if (_browser?.CoreWebView2 is { } core && WorkshopSite.IsTrusted(core.Source))
                core.PostWebMessageAsJson(JsonSerializer.Serialize(message));
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            AppLog.Debug("WorkshopSite", $"the page could not be told: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ the look

    private static string BuildScript()
    {
        var css = Regex.Replace(Asset("site.css"), "#([0-9A-Fa-f]{6})\\b", match =>
        {
            var color = Look.AppLook.ColorFor(0xFF000000 | Convert.ToUInt32(match.Groups[1].Value, 16));
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        });
        var words = new Dictionary<string, string>
        {
            ["none"] = "+ " + Strings.Item_Subscribe,
            ["busy"] = "...",
            ["subscribed"] = "\u2713 " + Strings.Item_Subscribed,
            ["update"] = Strings.ModUpdate_Update,
        };

        return Asset("site.js")
            .Replace("/*WORDS*/{}", JsonSerializer.Serialize(words), StringComparison.Ordinal)
            .Replace("/*CSS*/''", JsonSerializer.Serialize(css), StringComparison.Ordinal);
    }

    private static string Asset(string name)
    {
        using var stream = typeof(WorkshopSitePage).Assembly.GetManifestResourceStream("WorkshopSite." + name)
            ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task RestyleAsync()
    {
        try
        {
            if (_browser?.CoreWebView2 is not { } core || _scriptId is not { } old) return;

            _browser.DefaultBackgroundColor = Look.AppLook.DrawingColorFor(0xFF1B2838);
            _scriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildScript());
            core.RemoveScriptToExecuteOnDocumentCreated(old);
            core.Reload();
        }
        catch (Exception ex)
        {
            AppLog.Warn("WorkshopSite", $"the page could not be restyled: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ the strip

    private void SyncStrip()
    {
        BackButton.IsEnabled = _browser?.CoreWebView2?.CanGoBack == true;
        ForwardButton.IsEnabled = _browser?.CoreWebView2?.CanGoForward == true;
        var path = Uri.TryCreate(_address, UriKind.Absolute, out var uri) ? uri.AbsolutePath : string.Empty;
        ItemsTab.IsChecked = path == "/mods" || path.StartsWith("/mod/", StringComparison.Ordinal);
        ListsTab.IsChecked = path == "/lists" || path.StartsWith("/list/", StringComparison.Ordinal);
        ShowHereButton.Visibility = WorkshopSite.ModIdOf(_address) is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Go(string address)
    {
        _browser?.CoreWebView2?.Navigate(address);
        SyncStrip();
    }

    private void Back_Click(object sender, RoutedEventArgs e) => _browser?.CoreWebView2?.GoBack();

    private void Forward_Click(object sender, RoutedEventArgs e) => _browser?.CoreWebView2?.GoForward();

    private void Reload_Click(object sender, RoutedEventArgs e) => _browser?.CoreWebView2?.Reload();

    private void Items_Click(object sender, RoutedEventArgs e) => Go(WorkshopSite.Mods);

    private void Lists_Click(object sender, RoutedEventArgs e) => Go(WorkshopSite.Lists);

    private void Browser_Click(object sender, RoutedEventArgs e) => OpenOutside(_address);

    private async void ShowHere_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (WorkshopSite.ModIdOf(_address) is not { } id) return;

            await AppServices.ModCache.EnsureLoadedAsync();
            if (Find(id) is { } mod && await ModActions.OpenAsync(mod) is { } failed) MessageText.Text = failed;
        }
        catch (Exception ex)
        {
            AppLog.Warn("WorkshopSite", $"the mod could not be shown: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ what is over it

    // A web view is a window of its own laid over this one, so whatever opens over the page - Quick
    // View, the update dialog, a dimmed window - would open under it. It is hidden meanwhile.
    private void ShowBrowser() => BrowserHost.Visibility = PageCovers.Any ? Visibility.Hidden : Visibility.Visible;

    private void ShowFallback()
    {
        BrowserHost.Child = null;
        _browser = null;
        Fallback.Visibility = Visibility.Visible;
    }
}

/// <summary>What is open over the pages now, as MainWindow says.</summary>
internal static class PageCovers
{
    private static readonly HashSet<object> Open = [];

    public static bool Any => Open.Count > 0;

    public static event EventHandler? Changed;

    public static void Watch(UIElement element)
    {
        Set(element, element.IsVisible);
        element.IsVisibleChanged += (_, _) => Set(element, element.IsVisible);
    }

    public static void Set(object cover, bool open)
    {
        if (open ? Open.Add(cover) : Open.Remove(cover)) Changed?.Invoke(null, EventArgs.Empty);
    }
}
