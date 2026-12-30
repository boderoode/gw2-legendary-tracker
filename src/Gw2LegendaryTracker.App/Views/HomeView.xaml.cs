using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using System.Diagnostics;

namespace Gw2LegendaryTracker.App.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Tiles.Columns = e.NewSize.Width < 700 ? 1 : 2;
    }

    private void OnImportPlan(object sender, RoutedEventArgs e) => ImportRequested?.Invoke(this, EventArgs.Empty);

    public event EventHandler? ImportRequested;

    private void OnPractice(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.OpenPractice();

    private void OnPracticeProfession(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow window && DataContext is ViewModels.AppViewModel model &&
            model.Home.Player is { } player) window.OpenPractice().OpenProfession(player);
    }

    private void OnGuideNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
