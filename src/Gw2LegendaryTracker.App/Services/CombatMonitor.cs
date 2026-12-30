using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.Services;

/// <summary>One opt-in watch per Companion session. Archive windows only subscribe to updates.</summary>
internal sealed class CombatMonitor : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private CancellationTokenSource? _stop;
    private CombatInbox? _inbox;
    private bool _busy;
    private int _processed;

    internal event Action<bool>? Changed;
    internal bool Active => _inbox != null;
    internal string Status { get; private set; } = "";
    internal CombatMonitor() => _timer.Tick += Scan;

    internal bool Remember { get; private set; }
    private string _folder = "";
    private string WatchLabel => Remember ? "Watching across restarts" : "Watching until app exit";

    internal void Resume()
    {
        try
        {
            if (CombatArchive.Local().WatchFolder is { } folder) Start(folder, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = "Could not restore the combat log folder.";
        }
    }

    internal void Start(string folder, bool remember)
    {
        Stop();
        _folder = folder;
        Remember = remember;
        _stop = new();
        _inbox = new(CombatArchive.Local(), folder, remember);
        _processed = 0;
        Status = WatchLabel + "   ·   " + folder;
        Changed?.Invoke(false);
        _timer.Start();
        Scan(null, EventArgs.Empty);
    }

    internal void Stop()
    {
        _timer.Stop();
        _inbox = null;
        Remember = false;
        _stop?.Cancel();
        _stop?.Dispose();
        _stop = null;
        Status = "Folder monitoring stopped.";
        Changed?.Invoke(false);
    }

    private async void Scan(object? sender, EventArgs e)
    {
        if (_busy || _inbox is not { } inbox || _stop == null) return;
        var token = _stop.Token;
        _busy = true;
        try
        {
            var result = await Task.Run(() => inbox.Scan(token), token);
            if (_inbox != inbox) return;
            _processed += result.Imported;
            Status = $"{WatchLabel}   ·   {_processed} imported   ·   {result.Failed} unreadable   ·   {_folder}";
            if (result.Failed > 0) Status += "   ·   Try basic import or check .NET 10";
            Changed?.Invoke(result.Imported > 0);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            if (_inbox != inbox) return;
            Status = $"Cannot read {_folder}. Retrying automatically.";
            Changed?.Invoke(false);
        }
        finally { _busy = false; }
    }

    public void Dispose()
    {
        Stop();
        _timer.Tick -= Scan;
    }
}
