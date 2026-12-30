using System.Numerics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Gw2LegendaryTracker.App.Native;
using Gw2LegendaryTracker.App.Services;
using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Infrastructure.Mumble;

namespace Gw2LegendaryTracker.App.Views;

internal sealed class WorldPathWindow : Window, IDisposable
{
    private readonly CollectionsViewModel _model;
    private readonly MumbleLinkReader _reader = new();
    private readonly DispatcherTimer _timer;
    private readonly Pen _outline = new(Brushes.Black, 1.5);
    private readonly Pen _ring = new(Brushes.Gold, 3);
    private Int32Rect _bounds;
    private PlayerPosition? _player;
    private WorldCamera _camera;

    internal WorldPathWindow(CollectionsViewModel model)
    {
        _model = model;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        IsHitTestVisible = false;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += Update;
    }

    public void Dispose()
    {
        Stop();
        Close();
        _reader.Dispose();
    }

    internal void Start() => _timer.Start();

    internal void Stop()
    {
        _timer.Stop();
        if (IsVisible) Hide();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowStyles.SetExtendedStyle(new WindowInteropHelper(this).Handle,
            NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow | NativeMethods.WsExTransparent, true);
    }

    private void Update(object? sender, EventArgs e)
    {
        if (!_model.ShowWorldPath || !_model.IsTracking || !_model.HasRoute ||
            _reader.Read() is not { State: GameLinkState.Live, Position: { } player } ||
            player.MapId != _model.Next?.View.Location.MapId ||
            _reader.CurrentCamera() is not { } camera ||
            GameLogRegion.ForegroundBounds(camera.ProcessId) is not { } bounds)
        {
            if (IsVisible) Hide();
            return;
        }

        _player = player;
        _camera = camera;
        if (!IsVisible || bounds != _bounds)
        {
            if (!IsVisible) Show();
            if (NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, NativeMethods.HwndTopmost,
                bounds.X, bounds.Y, bounds.Width, bounds.Height, NativeMethods.SwpNoActivate))
            {
                _bounds = bounds;
            }
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_player is not { } player) return;
        var start = new Vector3((float)player.XMeters, (float)player.Height, (float)player.ZMeters);
        if (_model.ActiveTrail is { Count: > 1 } trail && trail.Any(p => p != Vector3.Zero && Vector3.DistanceSquared(p, start) < 400 * 400))
        {
            DrawTrail(dc, trail, start);
            return;
        }
        foreach (var leg in _model.Route.Take(4))
        {
            if (_model.HasGuide && leg.Number > 1) break;
            var location = leg.Number == 1 && _model.Next is { } next ? next.View.Location : leg.Step.View.Location;
            if ((leg.Number > 1 && leg.HasTeleport) || WorldCamera.Target(player, location) is not { } target) break;
            var length = Vector3.Distance(start, target);
            var active = leg.Number == 1;
            var color = active ? Brushes.Gold : Brushes.LightSkyBlue;
            var radius = active ? 4 : 2.5;
            for (float distance = 2; distance < Math.Min(length, 600); distance += 3)
            {
                var dot = Vector3.Lerp(start, target, distance / length) + Vector3.UnitY * 0.25f;
                if (_camera.Project(dot, (float)ActualWidth, (float)ActualHeight) is { } p)
                    dc.DrawEllipse(color, _outline, new Point(p.X, p.Y), radius, radius);
            }
            if (_camera.Project(target, (float)ActualWidth, (float)ActualHeight) is { } end)
            {
                dc.DrawEllipse(location.Height.HasValue ? color : null, active ? _ring : _outline,
                    new Point(end.X, end.Y), 11, 11);
            }
            start = target;
        }
    }

    private void DrawTrail(DrawingContext dc, IReadOnlyList<Vector3> trail, Vector3 player)
    {
        var pen = new Pen(Brushes.Turquoise, 4);
        Vector3 previous = default;
        Point? last = null;
        foreach (var vertex in trail)
        {
            if (vertex == Vector3.Zero || Vector3.DistanceSquared(vertex, player) > 400 * 400 ||
                _camera.Project(vertex + Vector3.UnitY * 0.15f, (float)ActualWidth, (float)ActualHeight) is not { } p)
            {
                last = null;
                continue;
            }

            var here = new Point(p.X, p.Y);
            if (last.HasValue && Vector3.DistanceSquared(vertex, previous) < 100 * 100)
            {
                dc.DrawLine(pen, last.Value, here);
            }
            dc.DrawEllipse(Brushes.Turquoise, _outline, here, 3, 3);
            last = here;
            previous = vertex;
        }
    }
}
