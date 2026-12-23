using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using TCFModManager.App.Localization;
using TCFModManager.App.Services;
using TCFModManager.App.ViewModels;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;
using TCFModManager.Core.SpModApi;

namespace TCFModManager.App.Views;

//
// Fork (1.5.2): Workshop (Experimental) - sp-mod.com itself, opened as any browser opens it, with a
// stylesheet and a script of SSPTMM's on it (Assets\WorkshopSite). The site loads its own pages and
// pictures; SSPTMM requests nothing from it here and reads nothing off it but the numbers of the mods,
// addons and versions shown, which is what its buttons need. Subscribing goes through the API's catalog like everywhere
// else - see WorkshopSite in Core for what a page may ask.
//
public partial class WorkshopSitePage : Page
{
    private WebView2? _browser;
    private Task? _starting;
    private string? _scriptId;
    private DateTime _startedAt;
    private readonly string _key = Guid.NewGuid().ToString("N"); // what the script's messages carry
    private string _address = WorkshopSite.ModsFor(null, AppServices.SptEnvironment.InstalledVersion);
    private ContextMenu? _menu;
    private readonly HashSet<(bool OfAddons, int Id)> _acting = []; // clicked, and not done yet

    public WorkshopSitePage()
    {
        InitializeComponent();

        // One page for as long as the app runs (its navigation entry keeps it), so nothing to undo.
        AppServices.Browse.InstalledIndexChanged += (_, _) => TellChanged();
        InstalledViewModel.ModsMoved += (_, _) => TellChanged();
        AppServices.HeldBack.Changed += (_, _) => TellChanged();
        Look.AppLook.Changed += async (_, _) => await RestyleAsync();
        PageCovers.Changed += (_, _) => ShowBrowser();
        AppServices.Followed.Changed += (_, _) => SyncStrip();
        AppServices.Addons.AddonsChanged += (_, _) => SyncStrip();
        SubNav.SiteGo = Go;
        SyncStrip();
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e) => await OpenAsync();

    private async Task OpenAsync()
    {
        try
        {
            ShowBrowser();
            await (_starting ??= StartAsync());
        }
        catch (Exception ex)
        {
            AppLog.Warn("WorkshopSite", $"the page could not be opened: {ex.Message}");
            ShowFallback();
        }
    }

    // The site is only running while its tab is open: left, it is paused, and back on it, it is told
    // what changed meanwhile.
    private void Page_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // Later, once the web view itself knows it is hidden: one that is showing cannot be paused.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, async () =>
        {
            try
            {
                if (Core is not { } core) return;

                if (!IsVisible)
                {
                    CloseMenu();
                    await core.TrySuspendAsync();
                    if (!IsVisible) return;
                }

                if (core.IsSuspended) core.Resume();
                Tell(new { kind = "look", css = BuildCss() });
                Tell(new { kind = "changed" });
            }
            catch (Exception ex)
            {
                AppLog.Debug("WorkshopSite", $"the page could not be paused or resumed: {ex.Message}");
            }
        });
    }

    // Null too when the web view's process has ended: asking for it then throws.
    private CoreWebView2? Core
    {
        get
        {
            try
            {
                return _browser?.CoreWebView2;
            }
            catch (Exception ex) when (ex is InvalidOperationException or COMException)
            {
                return null;
            }
        }
    }

    private void OnProcessFailed(CoreWebView2ProcessFailedKind kind)
    {
        AppLog.Warn("WorkshopSite", $"the web view stopped: {kind}");
        if (kind == CoreWebView2ProcessFailedKind.RenderProcessExited)
        {
            if (DateTime.UtcNow - _startedAt < TimeSpan.FromSeconds(10)) return;

            _startedAt = DateTime.UtcNow;
            Core?.Reload();
            return;
        }

        if (kind != CoreWebView2ProcessFailedKind.BrowserProcessExited) return;

        // Later: a web view cannot be thrown away from inside its own event. One that stops as soon
        // as it starts is left for Reload, or the next visit, to start again.
        Dispatcher.BeginInvoke(async () =>
        {
            var old = _browser;
            _browser = null;
            _starting = null;
            _scriptId = null;
            BrowserHost.Child = null;
            old?.Dispose();
            SyncStrip();
            if (IsVisible && DateTime.UtcNow - _startedAt > TimeSpan.FromSeconds(10)) await OpenAsync();
        });
    }

    private async Task StartAsync()
    {
        _startedAt = DateTime.UtcNow;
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
        core.ContextMenuRequested += (_, e) => OnContextMenu(e);
        core.WebMessageReceived += async (_, e) => await AnswerAsync(e);
        core.ProcessFailed += (_, e) => OnProcessFailed(e.ProcessFailedKind);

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
        WorkshopSiteRequest? request = null;
        var acting = false;
        try
        {
            request = WorkshopSite.IsTrusted(e.Source) ? WorkshopSite.Parse(e.WebMessageAsJson, _key) : null;
            if (request is null) return;

            if (request.Action == WorkshopSiteAction.Away)
            {
                CloseMenu();
                return;
            }

            await AppServices.ModCache.EnsureLoadedAsync();
            if (request.OfAddons) await AppServices.Addons.EnsureLoadedAsync();
            await AppServices.Browse.EnsureInstalledIndexAsync();
            SyncStrip(); // an author's name comes from what was just loaded

            if (request.Action == WorkshopSiteAction.States)
            {
                TellStates(request);
                return;
            }

            // One thing at a time for each: asking what a mod needs takes a while, and a second click
            // meanwhile would ask all of it again.
            var id = request.Ids[0];
            if (!_acting.Add((request.OfAddons, id))) return;
            acting = true;

            MessageText.Text = request.Action is WorkshopSiteAction.DownloadOnly or WorkshopSiteAction.InstallVersion && Find(id) is { } asked
                ? LocalizationService.Text(Strings.Browse_CheckingRequirementsFormat, asked.Name)
                : string.Empty;
            var said = request.OfAddons ? await ActOnAddonAsync(request.Action, id)
                : Find(id) is { } mod ? await ActAsync(request, mod, WorkshopSite.ModIdOf(e.Source) == id)
                : null;
            MessageText.Text = said ?? string.Empty;

            TellStates(new(WorkshopSiteAction.States, [id], request.OfAddons));
        }
        catch (Exception ex)
        {
            AppLog.Warn("WorkshopSite", $"a button on the page: {ex.Message}");
            MessageText.Text = ex switch
            {
                SpModApiException api => ApiProblems.Describe(api),
                HttpRequestException http => ApiProblems.Describe(http),
                _ => ex.Message,
            };

            // Answered all the same, or the page would wait for ever.
            if (request is { Action: WorkshopSiteAction.States }) Tell(new { kind = "failed", of = Of(request), ids = request.Ids });
            else if (request is { Ids.Count: > 0 }) TellStates(new(WorkshopSiteAction.States, [request.Ids[0]], request.OfAddons));
        }
        finally
        {
            if (acting) _acting.Remove((request!.OfAddons, request.Ids[0]));
        }
    }

    private static async Task<string?> ActAsync(WorkshopSiteRequest request, Mod mod, bool onItsPage)
    {
        switch (request.Action)
        {
            case WorkshopSiteAction.Subscribe when !ModActions.IsSubscribed(mod):
                return await SubscribeAsync(mod, onItsPage);
            case WorkshopSiteAction.Unsubscribe:
                return await ModActions.UnsubscribeAsync(mod);
            case WorkshopSiteAction.Update:
                await ModActions.UpdateAsync(mod);
                return null;
            case WorkshopSiteAction.Open:
                return await ModActions.OpenAsync(mod);
            case WorkshopSiteAction.Quick:
                AppServices.QuickView.Show(mod, request.Ids.Skip(1).Distinct().Select(Find).OfType<Mod>().ToList());
                return null;
            case WorkshopSiteAction.DownloadOnly:
                await AppServices.Browse.DownloadOnlyAsync(mod, onItsPage);
                return AppServices.Browse.StatusMessage;
            case WorkshopSiteAction.AddToCollection:
                return ModActions.AddToCollection(mod);
            case WorkshopSiteAction.InstallVersion:
                return await InstallVersionAsync(mod, request.Ids[1]);
            default:
                return null;
        }
    }

    // On the mod's own page there is no asking for that page to be read first: it is the one on screen.
    private static async Task<string?> SubscribeAsync(Mod mod, bool onItsPage)
    {
        if (!onItsPage) return await ModActions.SubscribeAsync(mod);

        await AppServices.Browse.SubscribeFromItemPageAsync(AppServices.Browse.BuildCard(mod));
        return AppServices.Browse.StatusMessage;
    }

    // As the item page's Versions tab does: the update dialog, which lists every version, for a mod
    // that is installed already.
    private static async Task<string?> InstallVersionAsync(Mod mod, int versionId)
    {
        if (ModActions.IsSubscribed(mod))
        {
            await ModActions.UpdateAsync(mod);
            return null;
        }

        var answer = await AppServices.SpModApi.GetModVersionsAsync(
            mod.Id.ToString(CultureInfo.InvariantCulture),
            new ModVersionsQuery { FilterId = versionId.ToString(CultureInfo.InvariantCulture), Include = "dependencies" });
        if (answer.Data.FirstOrDefault(v => v.Id == versionId) is not { } version)
            return LocalizationService.Text(Strings.Browse_NoVersionFormat, mod.Name);

        await AppServices.Browse.InstallVersionAsync(mod, version);
        return AppServices.Browse.StatusMessage;
    }

    private static async Task<string?> ActOnAddonAsync(WorkshopSiteAction action, int id)
    {
        if (AppServices.Addons.ById(id) is not { ModId: { } parentId } addon || Find(parentId) is not { } parent) return null;

        return action == WorkshopSiteAction.Subscribe && !AppServices.Browse.IsAddonInstalled(id)
            ? AppServices.Browse.SubscribeAddon(addon, parent)
            : await AppServices.Browse.OpenAddonAsync(addon, parent);
    }

    private static Mod? Find(int id) => AppServices.Browse.Catalog.FirstOrDefault(m => m.Id == id);

    private static string Of(WorkshopSiteRequest request) => request.OfAddons ? "addon" : "mod";

    // "hidden" for one the catalog does not have: this app's own listing, or one taken down. have is
    // the version installed of each mod, for the Versions tab.
    private void TellStates(WorkshopSiteRequest request)
    {
        var states = request.Ids.ToDictionary(Key, _ => "hidden");
        var have = new Dictionary<string, int>();
        var wanted = request.Ids.ToHashSet();
        if (request.OfAddons)
        {
            foreach (var addon in AppServices.Addons.AllAddons.Where(a => wanted.Contains(a.Id) && a.ModId is { } parent && Find(parent) is not null))
                states[Key(addon.Id)] = AppServices.Browse.IsAddonInstalled(addon.Id) ? "subscribed" : "none";
        }
        else
        {
            foreach (var mod in AppServices.Browse.Catalog.Where(m => wanted.Contains(m.Id)))
            {
                states[Key(mod.Id)] = ModActions.CanUpdate(mod) ? "update" : ModActions.IsSubscribed(mod) ? "subscribed" : "none";
                if (AppServices.Browse.InstalledMatchFor(mod)?.InstalledVersion is { } installed
                    && mod.Versions?.FirstOrDefault(v => string.Equals(v.Version, installed, StringComparison.OrdinalIgnoreCase)) is { } version)
                {
                    have[Key(mod.Id)] = version.Id;
                }
            }
        }

        Tell(new { kind = "states", of = Of(request), states, have });

        static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ the right-click menu

    // SSPTMM's own menu on a link to a mod, or on a mod's own page; the web view's everywhere else, and
    // where there is text or a picture to copy or a box to type in.
    private void OnContextMenu(CoreWebView2ContextMenuRequestedEventArgs e)
    {
        try
        {
            var target = e.ContextMenuTarget;
            if (!WorkshopSite.IsTrusted(target.PageUri) || target.IsEditable || target.HasSelection) return;

            var id = target.HasLinkUri ? WorkshopSite.ModIdOf(target.LinkUri)
                : target.Kind == CoreWebView2ContextMenuTargetKind.Page ? WorkshopSite.ModIdOf(target.PageUri) : null;
            if (id is not { } wanted || Find(wanted) is not { } mod || _browser is not { } browser) return;

            e.Handled = true;

            // Later: a menu cannot be opened from inside the web view's own event.
            Dispatcher.BeginInvoke(() =>
            {
                CloseMenu();
                _menu = Behaviors.ModContextMenu.For(mod, browser, said => MessageText.Text = said);
                _menu.IsOpen = true;
                Tell(new { kind = "menu" });
            });
        }
        catch (Exception ex)
        {
            AppLog.Debug("WorkshopSite", $"no menu: {ex.Message}");
        }
    }

    // A click on the page is another process's, so the menu never hears of it by itself: the script
    // says so (Away).
    private void CloseMenu()
    {
        if (_menu is { } menu) menu.IsOpen = false;
        _menu = null;
    }

    private void TellChanged() => Dispatcher.BeginInvoke(() => Tell(new { kind = "changed" }));

    // Only to sp-mod.com's own pages: which mods are installed is nobody else's business. Not to one
    // that is paused either; it is told on coming back.
    private void Tell(object message)
    {
        try
        {
            if (IsVisible && Core is { IsSuspended: false } core && WorkshopSite.IsTrusted(core.Source))
                core.PostWebMessageAsJson(JsonSerializer.Serialize(message));
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            AppLog.Debug("WorkshopSite", $"the page could not be told: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ the look

    private static string BuildCss() => Regex.Replace(Asset("site.css"), "#([0-9A-Fa-f]{6})\\b", match =>
    {
        var color = Look.AppLook.ColorFor(0xFF000000 | Convert.ToUInt32(match.Groups[1].Value, 16));
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    });

    private string BuildScript()
    {
        var words = new Dictionary<string, string>
        {
            ["none"] = "+ " + Strings.Item_Subscribe,
            ["busy"] = "...",
            ["subscribed"] = "\u2713 " + Strings.Item_Subscribed,
            ["update"] = Strings.ModUpdate_Update,
            ["remove"] = Strings.Item_Unsubscribe,
            ["quick"] = Strings.Menu_QuickView,
            ["download"] = Strings.Item_DownloadOnly,
            ["collect"] = Strings.Menu_AddToCollection,
            ["version"] = Strings.Item_VersionInstall,
            ["switch"] = Strings.Item_VersionSwitch,
            ["installed"] = "\u2713 " + Strings.Item_VersionInstalled,
        };

        return Asset("site.js")
            .Replace("/*WORDS*/{}", JsonSerializer.Serialize(words), StringComparison.Ordinal)
            .Replace("/*KEY*/''", JsonSerializer.Serialize(_key), StringComparison.Ordinal)
            .Replace("/*CSS*/''", JsonSerializer.Serialize(BuildCss()), StringComparison.Ordinal);
    }

    private static string Asset(string name)
    {
        using var stream = typeof(WorkshopSitePage).Assembly.GetManifestResourceStream("WorkshopSite." + name)
            ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // The page open now is told, not loaded again: that would ask the site for it once per colour
    // tried. The script changes for the pages after it, once more if the look did meanwhile.
    private async Task RestyleAsync()
    {
        Tell(new { kind = "look", css = BuildCss() });
        _restyle = true;
        if (_restyling) return;

        _restyling = true;
        try
        {
            while (_restyle && Core is { } core && _scriptId is { } old)
            {
                _restyle = false;
                _browser!.DefaultBackgroundColor = Look.AppLook.DrawingColorFor(0xFF1B2838);
                _scriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(BuildScript());
                core.RemoveScriptToExecuteOnDocumentCreated(old);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("WorkshopSite", $"the page could not be restyled: {ex.Message}");
        }
        finally
        {
            _restyling = false;
        }
    }

    private bool _restyle;
    private bool _restyling;

    // ------------------------------------------------------------------ the strip

    private void SyncStrip()
    {
        BackButton.IsEnabled = Core?.CanGoBack == true;
        ForwardButton.IsEnabled = Core?.CanGoForward == true;
        var path = Uri.TryCreate(_address, UriKind.Absolute, out var uri) ? uri.AbsolutePath : string.Empty;
        SubNav.ShowSitePath(path);

        var author = Author();
        ShowHereButton.Visibility = author is not null || WorkshopSite.ModIdOf(_address) is not null || WorkshopSite.AddonIdOf(_address) is not null
            ? Visibility.Visible : Visibility.Collapsed;
        FollowButton.Visibility = author is null ? Visibility.Collapsed : Visibility.Visible;
        if (author is { Name: { } name } who)
            FollowText.Text = LocalizationService.Text(AppServices.Followed.IsFollowing(who.Id) ? Strings.Workshop_UnfollowFormat : Strings.Workshop_FollowFormat, name);
    }

    // Whose page this is, when they have a mod or an addon in the catalog: their name is read there.
    private Owner? Author() => WorkshopSite.AuthorIdOf(_address) is not { } id ? null
        : (AppServices.Browse.Catalog.Select(m => m.Owner).FirstOrDefault(o => o?.Id == id)
            ?? AppServices.Addons.AllAddons.Select(a => a.Owner).FirstOrDefault(o => o?.Id == id)) is { Name.Length: > 0 } owner ? owner : null;

    private void Follow_Click(object sender, RoutedEventArgs e)
    {
        if (Author() is { } author) AppServices.Followed.Set(author.Id, author.Name, !AppServices.Followed.IsFollowing(author.Id));
        SyncStrip();
    }

    private void Go(string address)
    {
        _address = address;
        if (Core is { } core) core.Navigate(address);
        else _ = OpenAsync();
        SyncStrip();
    }

    private void Back_Click(object sender, RoutedEventArgs e) => Core?.GoBack();

    private void Forward_Click(object sender, RoutedEventArgs e) => Core?.GoForward();

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (Core is { } core) core.Reload();
        else _ = OpenAsync();
    }

    private void Browser_Click(object sender, RoutedEventArgs e) => OpenOutside(_address);

    private async void ShowHere_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Author() is { Name: { } name } author)
            {
                ModActions.ShowAuthor(name, author.Id);
                return;
            }

            await AppServices.ModCache.EnsureLoadedAsync();
            if (WorkshopSite.AddonIdOf(_address) is { } addonId)
            {
                await AppServices.Addons.EnsureLoadedAsync();
                if (await ActOnAddonAsync(WorkshopSiteAction.Open, addonId) is { } said) MessageText.Text = said;
                return;
            }

            if (WorkshopSite.ModIdOf(_address) is { } id && Find(id) is { } mod && await ModActions.OpenAsync(mod) is { } failed) MessageText.Text = failed;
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
