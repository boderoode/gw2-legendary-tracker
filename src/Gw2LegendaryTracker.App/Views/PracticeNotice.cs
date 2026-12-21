using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Gw2LegendaryTracker.App.Native;
using Gw2LegendaryTracker.App.Services;

namespace Gw2LegendaryTracker.App.Views;

internal enum PracticeStatus { OverlayOn, OverlayOff, Playing, Paused }

/// <summary>One short, click-through notification, independent of skill detection.</summary>
internal sealed class PracticeNotice : Window
{
    private static PracticeNotice? _active;

    internal static void Notify(PracticeStatus status)
    {
        if (Application.Current?.MainWindow is not { IsLoaded: true } main || main.Dispatcher.HasShutdownStarted) return;
        _active?.Close();
        var notice = new PracticeNotice(status);
        _active = notice;
        notice.Closed += (_, _) => { if (_active == notice) _active = null; };
        notice.Show();
    }

    internal PracticeNotice(PracticeStatus status)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = ShowInTaskbar = Focusable = IsHitTestVisible = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SizeToContent = SizeToContent.WidthAndHeight;
        Opacity = 0;
        Title = "Tyria · Combat Helper";
        var message = status switch
        {
            PracticeStatus.OverlayOn => "Combat Helper overlay aan",
            PracticeStatus.OverlayOff => "Combat Helper overlay uit",
            PracticeStatus.Playing => "Oefening gestart",
            _ => "Oefening gepauzeerd"
        };
        var accent = status is PracticeStatus.OverlayOn or PracticeStatus.Playing
            ? Color.FromRgb(135, 227, 207) : Color.FromRgb(255, 195, 106);
        var brush = new SolidColorBrush(accent);
        Content = new Border
        {
            CornerRadius = new(10), Padding = new(18, 10, 18, 10),
            Background = new SolidColorBrush(Color.FromArgb(238, 17, 21, 30)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(145, accent.R, accent.G, accent.B)),
            BorderThickness = new(1),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new Border { Width = 9, Height = 9, CornerRadius = new(5), Background = brush, Margin = new(0, 0, 11, 0) },
                    new TextBlock { Text = message, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }
                }
            }
        };
        Loaded += (_, _) =>
        {
            CenterOnGame();
            var fade = new DoubleAnimationUsingKeyFrames();
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(90)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(1200)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(1500)));
            fade.Completed += (_, _) => { if (IsVisible) Close(); };
            BeginAnimation(OpacityProperty, fade);
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.SetExtendedStyle(new WindowInteropHelper(this).Handle,
            NativeMethods.WsExNoActivate | NativeMethods.WsExTransparent | NativeMethods.WsExToolWindow, true);
    }

    private void CenterOnGame()
    {
        GameLogRegion? game;
        try { game = GameLogRegion.Find(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return; }
        if (game == null) return;
        var client = game.Client;
        var hwnd = new WindowInteropHelper(this).Handle;
        void Position()
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            NativeMethods.SetWindowPos(hwnd, NativeMethods.HwndTopmost,
                client.X + (client.Width - (int)Math.Round(ActualWidth * dpi.DpiScaleX)) / 2,
                client.Y + (client.Height - (int)Math.Round(ActualHeight * dpi.DpiScaleY)) / 2,
                0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
        }
        Position();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(() => { if (IsVisible) Position(); });
    }
}
