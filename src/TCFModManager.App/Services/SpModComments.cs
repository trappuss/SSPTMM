using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Wpf;

namespace TCFModManager.App.Services;

//
// A Comments tab: the mod's own page on sp-mod.com, opened at its comments, in a web view. There is
// no API for comments. Fork (1.5.1): the page is shown as the site serves it - nothing in it is read,
// hidden or changed.
//
// A web view is a window of its own laid over the app, which a scrolling page cannot clip, so on
// this tab the page stops scrolling and the comments fill the space under the tabs.
//
// The item page gives it the elements it shows - the host for the web view, and the fallback without
// one - and asks, through wantedUrl, which comments it wants right now (null: none).
//
internal sealed class SpModComments
{
    private readonly ScrollViewer _scroll;
    private readonly Border _host;
    private readonly FrameworkElement _fallback;
    private readonly Func<string?> _wantedUrl;

    // Created the first time the tab is opened and reused after.
    private WebView2? _comments;

    public SpModComments(ScrollViewer scroll, Border host, FrameworkElement fallback, Func<string?> wantedUrl)
    {
        _scroll = scroll;
        _host = host;
        _fallback = fallback;
        _wantedUrl = wantedUrl;

        _scroll.SizeChanged += (_, _) => Size();
    }

    public async Task ShowAsync()
    {
        if (_wantedUrl() is not { } url) return;

        _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;

        if (!WebViews.IsAvailable)
        {
            ShowFallback();
            return;
        }

        if (_comments is null)
        {
            _comments = new WebView2 { DefaultBackgroundColor = Look.AppLook.DrawingColorFor(0xFF1B2838) };
            _host.Child = _comments;

            var started = await WebViews.InitializeAsync(_comments);
            if (!started)
            {
                _host.Child = null;
                _comments = null;
                if (StillWants(url)) ShowFallback();
                return;
            }

            var core = _comments.CoreWebView2;
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                MarkupActions.OpenInBrowser(e.Uri);
            };
            core.NavigationStarting += (_, e) =>
            {
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) && !WebViews.IsSpModPage(uri) && uri.Scheme != "about")
                {
                    e.Cancel = true;
                    MarkupActions.OpenInBrowser(e.Uri);
                }
            };
        }

        // The first start of the web view takes a moment, in which another page may have been
        // opened or another tab chosen: these comments are then no longer wanted.
        if (!StillWants(url)) return;

        _fallback.Visibility = Visibility.Collapsed;
        _host.Visibility = Visibility.Visible;
        Size();

        if (_comments.CoreWebView2 is { } web && !string.Equals(web.Source, url, StringComparison.OrdinalIgnoreCase))
        {
            web.Navigate(url);
        }
    }

    public void Hide()
    {
        _host.Visibility = Visibility.Collapsed;
        _fallback.Visibility = Visibility.Collapsed;
        _scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
    }

    private bool StillWants(string url) => string.Equals(_wantedUrl(), url, StringComparison.OrdinalIgnoreCase);

    private void ShowFallback()
    {
        _host.Visibility = Visibility.Collapsed;
        _fallback.Visibility = Visibility.Visible;
    }

    // Down to the bottom of the page area, from wherever the comments start.
    private void Size()
    {
        if (_host.Visibility != Visibility.Visible || !_host.IsLoaded) return;

        _host.Dispatcher.BeginInvoke(() =>
        {
            if (_host.Visibility != Visibility.Visible) return;
            var top = _host.TranslatePoint(new Point(0, 0), _scroll).Y;
            _host.Height = Math.Max(200, _scroll.ActualHeight - top - 24);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
