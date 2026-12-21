using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Gw2LegendaryTracker.App.Native;
using Gw2LegendaryTracker.App.Services;

namespace Gw2LegendaryTracker.App.Views;

public partial class PracticeStrip : Window
{
    private readonly System.Windows.Threading.DispatcherTimer _dock = new() { Interval = TimeSpan.FromMilliseconds(750) };
    private Int32Rect _bounds;
    private nint _game;
    private bool _dragged;
    private bool _foreground;
    public PracticeStrip()
    {
        InitializeComponent();
        _dock.Tick += (_, _) => DockToGame();
        Loaded += (_, _) => { DockToGame(); _dock.Start(); };
        Closed += (_, _) => _dock.Stop();
    }
    internal event EventHandler? Toggle;

    private void DockToGame()
    {
        if (!IsVisible) return;
        GameLogRegion? area;
        try { area = GameLogRegion.Find(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return; }
        if (area == null) { _foreground = false; return; }
        var client = area.Client;
        if (_bounds == client && _game == area.Window)
        {
            if (area.Foreground && !_foreground)
                WindowStyles.BringToTopWithoutActivation(new WindowInteropHelper(this).Handle);
            _foreground = area.Foreground;
            return;
        }
        if (_dragged && _game == 0) return;
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Ceiling(ActualWidth * scale.DpiScaleX);
        var height = (int)Math.Ceiling(ActualHeight * scale.DpiScaleY);
        if (width <= 0 || height <= 0) return;
        // Dock independently of OCR, even on a mount or with the world map open.
        if (NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, NativeMethods.HwndTopmost,
            client.X + Math.Max(0, (client.Width - width) / 2),
            client.Y + Math.Max(0, client.Height - Math.Clamp(client.Height / 7, 150, 360) - height),
            0, 0, NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate))
        {
            _bounds = client;
            _game = area.Window;
            _foreground = area.Foreground;
        }
    }
    internal void Waiting(string reason)
    {
        State.Text = "GW2 · " + reason;
        State.ToolTip = reason;
    }
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.SetExtendedStyle(new WindowInteropHelper(this).Handle,
            NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow, true);
    }
    internal void ShowCue(string key, string name, string next, bool active)
    {
        State.ToolTip = null;
        KeyNow.Text = key;
        KeyAfter.Text = next;
        Skill.Text = name;
        CurrentButton.ToolTip = "Click to pause or resume. Right-click for Next step.";
        State.Text = active ? "TIMED     →     NEXT" : "PAUSED";
    }

    private void Play(object sender, RoutedEventArgs e) => Toggle?.Invoke(this, EventArgs.Empty);
    internal void ShowWeaponHint(string active, string hint)
    {
        State.Text = active;
        State.Foreground = CurrentButton.Background = System.Windows.Media.Brushes.Orange;
        KeyNow.Text = hint.StartsWith("Switch", StringComparison.Ordinal) ? "Swap" : "?";
        Skill.Text = hint;
    }
    internal void ShowFollow(string mode, bool canAdvance)
    {
        if (State.Text.StartsWith("CD ", StringComparison.Ordinal) || State.Text.StartsWith("NEXT ", StringComparison.Ordinal))
            State.Text = "FOLLOW · " + State.Text;
        else
            State.Text = mode + (canAdvance ? "  ·  Ctrl+Alt+N" : "  ·  Step");
    }
    internal void ShowCooldown(decimal? current, decimal? next, bool waiting)
    {
        var active = current.HasValue || next.HasValue;
        CurrentButton.Background = current.HasValue ? System.Windows.Media.Brushes.Orange : System.Windows.Media.Brushes.Aquamarine;
        State.Foreground = active ? System.Windows.Media.Brushes.Orange : System.Windows.Media.Brushes.Aquamarine;
        if (waiting) State.Text = $"WAIT · CD {current:0.#}s";
        else if (active) State.Text = (current.HasValue ? $"CD {current:0.#}s  " : "") +
            (next.HasValue ? $"NEXT {next:0.#}s" : "");
    }
    private void HideStrip(object sender, RoutedEventArgs e) => Close();
    private void Drag(object sender, MouseButtonEventArgs e)
    {
        _dragged = true;
        DragMove();
    }
}
