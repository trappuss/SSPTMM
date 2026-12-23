using System.Windows;
using System.Windows.Controls;
using TCFModManager.Core.Services;

namespace TCFModManager.App.Views;

// Fork (1.5.2): the notice over the Workshop's Home and Browse. See the header of the XAML.
public partial class WorkshopNotice : UserControl
{
    public WorkshopNotice()
    {
        InitializeComponent();
    }

    // Read again each time the page is shown: closing it on Home closes it on Browse too.
    private void Notice_Loaded(object sender, RoutedEventArgs e) => Refresh();

    private void Notice_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true) Refresh();
    }

    private void Refresh() =>
        Panel.Visibility = new SettingsService().Load().WorkshopNoticeClosed ? Visibility.Collapsed : Visibility.Visible;

    private void Open_Click(object sender, RoutedEventArgs e) => AppNavigation.Navigate(typeof(WorkshopSitePage));

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        var service = new SettingsService();
        var settings = service.Load();
        settings.WorkshopNoticeClosed = true;
        service.Save(settings);
        Panel.Visibility = Visibility.Collapsed;
    }
}
