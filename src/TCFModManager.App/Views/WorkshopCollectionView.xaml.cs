using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TCFModManager.App.Services;
using TCFModManager.App.ViewModels;
using TCFModManager.Core.Services;

namespace TCFModManager.App.Views;

//
// A collection's Workshop page. MainWindow shows it over the page area when a collection is opened
// (the item page's "In N of your collections", the Collections page's View collection); an item
// opened from it goes over it, and closing that item page brings this back.
//
public partial class WorkshopCollectionView : UserControl
{
    private WorkshopCollectionViewModel? _viewModel;

    public WorkshopCollectionView()
    {
        InitializeComponent();

        // The mouse's back button, anywhere on the page.
        MouseUp += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.XButton1) return;
            e.Handled = true;
            Close();
        };
    }

    /// <summary>True while a collection is open here, shown or hidden under an item page.</summary>
    public bool IsOpen => _viewModel is not null;

    /// <summary>Opens one of this install's mod lists. False when there is nothing to open.</summary>
    public bool Show(CollectionRequest request)
    {
        // Fork (1.5.1): a copy of a public list opens as it was saved, like any other.
        if (AppServices.ModLists.Find(request.ListId) is not { } list) return false;

        var viewModel = new WorkshopCollectionViewModel(list);
        var ready = AppServices.ModCache.IsLoaded;
        Attach(viewModel);

        Reveal();
        Scroll.ScrollToTop();

        if (!ready) _ = ShowAgainWithCatalogAsync(viewModel, list.Id);
        return true;
    }

    // Opened before the catalog was read - from Favorites or Collections, when the app starts there:
    // its items are known by name only until it is, so the page is made again then.
    private async Task ShowAgainWithCatalogAsync(WorkshopCollectionViewModel opened, Guid listId)
    {
        try
        {
            await AppServices.ModCache.EnsureLoadedAsync();
            await AppServices.Addons.EnsureLoadedAsync();
            await AppServices.Browse.EnsureInstalledIndexAsync();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Collections", $"the catalog could not be read for a collection's page: {ex.Message}");
        }

        if (!ReferenceEquals(_viewModel, opened) || !AppServices.ModCache.IsLoaded) return;
        if (AppServices.ModLists.Find(listId) is { } list) Attach(new WorkshopCollectionViewModel(list) { Message = opened.Message });
    }

    private void Attach(WorkshopCollectionViewModel? viewModel)
    {
        _viewModel?.Detach();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    /// <summary>Shows the open collection again, as it was.</summary>
    public void Reveal()
    {
        if (_viewModel is null) return;

        Visibility = Visibility.Visible;

        // Focus so Esc reaches this rather than the page underneath.
        Focus();
    }

    /// <summary>Hides the open collection while an item page is over it.</summary>
    public void Hide() => Visibility = Visibility.Collapsed;

    public void Close()
    {
        var wasOpen = _viewModel is not null;

        Attach(null);
        Visibility = Visibility.Collapsed;

        if (wasOpen) Closed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised when the page closes - whatever it was opened over comes back.</summary>
    public event EventHandler? Closed;

    private void View_KeyDown(object sender, KeyEventArgs e)
    {
        var back = e.Key == Key.Escape || (e.Key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt) ||
                   (e.SystemKey == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt);
        if (!back) return;

        e.Handled = true;
        Close();
    }

    // The first two breadcrumbs lead back to the page this was opened over.
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // Fork (1.4.3): the list of waiting updates (UpdateListButton), from the arrow beside Update all
    // or a right-click on it.
    private void UpdateAll_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        UpdateListButton.Open();
    }

    private void UpdateListButton_Opening(object? sender, EventArgs e) => _viewModel?.OpenUpdateList();

    private void Item_Click(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WorkshopCollectionItem item) return;

        // The author's name in the row is a link of its own.
        if (e.OriginalSource is System.Windows.Documents.TextElement text
            && (text is System.Windows.Documents.Hyperlink || text.Parent is System.Windows.Documents.Hyperlink)) return;

        e.Handled = true;
        _viewModel?.OpenItemCommand.Execute(item);
    }
}
