using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Gw2LegendaryTracker.App.Native;
using Gw2LegendaryTracker.App.Services;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.Views;

/// <summary>One non-activating surface in physical game coordinates. Never receives game input.</summary>
internal sealed partial class SkillHighlights : Window
{
    private static readonly Brush Mint = new SolidColorBrush(Color.FromRgb(105, 255, 215));
    private static readonly Brush Violet = new SolidColorBrush(Color.FromRgb(197, 173, 255));
    private static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(255, 193, 91));
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(15, 20, 29));
    private readonly Canvas _canvas = new();
    private readonly Border _current = Ring(3);
    private readonly Border _next = Ring(2);
    private readonly TextBlock _key = new() { Foreground = Ink, FontSize = 14, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _tag = new() { CornerRadius = new(4), Padding = new(5, 1, 5, 1) };
    private readonly TextBlock _title = new() { FontWeight = FontWeights.Bold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _body = new() { Foreground = Brushes.White, FontSize = 13, TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 68 };
    private readonly Border _tooltip = new() { Background = Ink, CornerRadius = new(6), Padding = new(10, 7, 10, 7),
        BorderThickness = new(1), Visibility = Visibility.Collapsed, MaxWidth = 350 };
    private readonly DispatcherTimer _hover = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private GameLogRegion? _area;
    private SkillCue? _now, _after, _shown;
    private nint _handle;
    private const int Headroom = 216;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out CursorPoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorPoint { public int X, Y; }

    internal SkillHighlights()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = ShowInTaskbar = Focusable = IsHitTestVisible = false;
        Topmost = true;
        Width = Height = 1;
        Title = "Tyria · Skill highlights";
        _tag.Child = _key;
        _tooltip.Child = new StackPanel { Children = { _title, _body } };
        _canvas.Children.Add(_next);
        _canvas.Children.Add(_current);
        _canvas.Children.Add(_tag);
        _canvas.Children.Add(_tooltip);
        Content = new Viewbox { Stretch = Stretch.Fill, Child = _canvas };
        _hover.Tick += (_, _) => CheckPointer();
        Closed += (_, _) => _hover.Stop();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        WindowStyles.SetExtendedStyle(_handle, NativeMethods.WsExNoActivate |
            NativeMethods.WsExTransparent | NativeMethods.WsExToolWindow, true);
    }

    private static Border Ring(double thickness) => new()
    {
        BorderBrush = Ink, BorderThickness = new(1), CornerRadius = new(6),
        Child = new Border { BorderThickness = new(thickness), CornerRadius = new(5),
            Child = new Border { BorderBrush = Ink, BorderThickness = new(1), CornerRadius = new(3) } }
    };

    internal void Clear()
    {
        _hover.Stop();
        _area = null;
        _shown = null;
        _tooltip.Visibility = Visibility.Collapsed;
        if (IsVisible) Hide();
    }

    internal void Present(GameLogRegion area, SkillCue? now, SkillCue? after)
    {
        if (now == null && after == null || !area.CanRead()) { Clear(); return; }
        if (_area != area || !IsVisible)
        {
            _area = area;
            _canvas.Width = area.Crop.Width;
            _canvas.Height = area.Crop.Height + Headroom;
            if (!IsVisible) Show();
            if (!NativeMethods.SetWindowPos(_handle, NativeMethods.HwndTopmost,
                area.Client.X + area.Crop.X, area.Client.Y + area.Crop.Y - Headroom,
                area.Crop.Width, area.Crop.Height + Headroom, NativeMethods.SwpNoActivate))
            {
                Clear();
                return;
            }
            _hover.Start();
        }
        _now = now;
        _after = now?.Icon == after?.Icon ? null : after;
        Place(_current, _now, Mint);
        Place(_next, _after, Violet);
        _tag.Visibility = now == null ? Visibility.Collapsed : Visibility.Visible;
        if (now != null)
        {
            _tag.Background = now.Seconds.HasValue ? Amber : Mint;
            _key.Text = now.Seconds is decimal seconds ? $"{now.Key} · {seconds:0.#}s" : now.Key;
            _tag.MaxWidth = Math.Min(146, _canvas.Width);
            _tag.Measure(new Size(_tag.MaxWidth, 32));
            Canvas.SetLeft(_tag, Math.Clamp(now.Icon.X + (now.Icon.Size - _tag.DesiredSize.Width) / 2,
                0, _canvas.Width - _tag.DesiredSize.Width));
            Canvas.SetTop(_tag, Headroom + now.Icon.Y - _tag.DesiredSize.Height - 3);
        }
        CheckPointer();
    }

    private static void Place(Border ring, SkillCue? cue, Brush color)
    {
        ring.Visibility = cue == null ? Visibility.Collapsed : Visibility.Visible;
        if (cue == null) return;
        ((Border)ring.Child).BorderBrush = cue.Seconds.HasValue ? Amber : color;
        // GW2 prints bindings on the last pixel rows. Keep the lower stroke below the text.
        ring.Width = cue.Icon.Size + 4;
        ring.Height = cue.Icon.Size + 9;
        Canvas.SetLeft(ring, cue.Icon.X - 2);
        Canvas.SetTop(ring, Headroom + cue.Icon.Y - 2);
    }

    private void CheckPointer()
    {
        if (_area is not { } area || !area.CanRead()) { Clear(); return; }
        if (!GetCursorPos(out var cursor)) return;
        int x = cursor.X - area.Client.X - area.Crop.X;
        int y = cursor.Y - area.Client.Y - area.Crop.Y;
        bool Over(SkillCue? cue) => cue?.Icon is { } icon && x >= icon.X && x < icon.X + icon.Size &&
            y >= icon.Y && y < icon.Y + icon.Size;
        ShowTip(Over(_now) ? _now : Over(_after) ? _after : null);
    }

    private void ShowTip(SkillCue? hit)
    {
        if (ReferenceEquals(hit, _shown)) return;
        _shown = hit;
        _tooltip.Visibility = hit == null ? Visibility.Collapsed : Visibility.Visible;
        if (hit == null) return;
        _title.Foreground = _tooltip.BorderBrush = hit.Seconds.HasValue ? Amber : hit == _now ? Mint : Violet;
        _title.Text = $"{(hit == _now ? "NOW" : "NEXT")}   {hit.Key}   ·   {hit.Name}";
        _body.Text = hit.Tip;
        _tooltip.Measure(new Size(350, Headroom));
        Canvas.SetLeft(_tooltip, Math.Clamp(hit.Icon.X + (hit.Icon.Size - _tooltip.DesiredSize.Width) / 2,
            0, _canvas.Width - _tooltip.DesiredSize.Width));
        Canvas.SetTop(_tooltip, 0);
    }
}
