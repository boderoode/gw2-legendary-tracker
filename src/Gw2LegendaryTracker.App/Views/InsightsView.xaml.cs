using System.Windows.Controls;
using System.Windows.Threading;
using Gw2LegendaryTracker.App.ViewModels;

namespace Gw2LegendaryTracker.App.Views;

public partial class InsightsView : UserControl
{
    public InsightsView()
    {
        InitializeComponent();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => (DataContext as InsightsViewModel)?.Tick();
        TimerPanel.IsVisibleChanged += (_, _) => timer.IsEnabled = TimerPanel.IsVisible;
    }
}
