using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Gw2LegendaryTracker.App.Native;

namespace Gw2LegendaryTracker.App.Views;

internal sealed class LogSelectionWindow : Window
{
    private readonly GameLogRegion _game;
    private readonly Border _outline = new()
    {
        BorderBrush = Brushes.Aquamarine,
        BorderThickness = new Thickness(2),
        Background = new SolidColorBrush(Color.FromArgb(32, 90, 255, 211)),
        Visibility = Visibility.Collapsed,
    };

    private readonly TextBlock _instructions = new()
    {
        Text = "Drag around the English Combat tab’s outgoing damage lines only.   ·   Esc to cancel",
        Background = new SolidColorBrush(Color.FromRgb(25, 28, 38)),
        Foreground = Brushes.White,
        Padding = new Thickness(18, 12, 18, 12),
        FontSize = 17,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Top,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(12),
    };

    private Point? _start;
    public GameLogRegion? Selection { get; private set; }

    public LogSelectionWindow(GameLogRegion game)
    {
        _game = game;
        Title = "Select the GW2 combat log";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(45, 0, 0, 0));
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.Cross;
        Content = new Grid { Children = { new Canvas { Children = { _outline } }, _instructions } };
        Loaded += (_, _) =>
        {
            var bounds = game.Client;
            NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, NativeMethods.HwndTopmost,
                bounds.X, bounds.Y, bounds.Width, bounds.Height, 0);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
        MouseLeftButtonDown += (_, e) =>
        {
            _start = e.GetPosition(this);
            _instructions.Visibility = Visibility.Hidden;
            CaptureMouse();
        };
        MouseMove += (_, e) =>
        {
            if (_start is { } start)
            {
                var rect = new Rect(start, e.GetPosition(this));
                _outline.Visibility = Visibility.Visible;
                Canvas.SetLeft(_outline, rect.Left);
                Canvas.SetTop(_outline, rect.Top);
                _outline.Width = rect.Width;
                _outline.Height = rect.Height;
            }
        };
        MouseLeftButtonUp += Finish;
    }

    private void Finish(object sender, MouseButtonEventArgs e)
    {
        if (_start is not { } start)
        {
            return;
        }

        _start = null;
        ReleaseMouseCapture();
        var area = new Rect(PointToScreen(start), PointToScreen(e.GetPosition(this)));
        var client = _game.Client;
        var x = (int)area.X - client.X;
        var y = (int)area.Y - client.Y;
        var invalid = area.Width is < 100 or > 1600 || area.Height is < 24 or > 800;
        if (invalid || x < 0 || y < 0 ||
            x + area.Width > client.Width || y + area.Height > client.Height)
        {
            _outline.Visibility = Visibility.Hidden;
            _instructions.Text = "Select a smaller log area inside GW2 (100–1600 × 24–800 pixels).   ·   Esc to cancel";
            _instructions.Visibility = Visibility.Visible;
            return;
        }

        Selection = _game with { Crop = new Int32Rect(x, y, (int)area.Width, (int)area.Height) };
        DialogResult = true;
    }
}
