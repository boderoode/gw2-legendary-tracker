using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using Gw2LegendaryTracker.App.Native;
using Gw2LegendaryTracker.App.Services;
using Gw2LegendaryTracker.App.Views;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.ViewModels;

public sealed partial class DpsViewModel : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _timer;
    private CancellationTokenSource? _connection;
    private ArcBridge _bridge = new();
    private DamageReading _reading;
    private BridgeStatus _status;
    private long? _demoStart;
    private readonly CombatLogMeter _log = new();
    private GameLogRegion? _region;
    private CombatTextReader? _reader;
    private bool _readingFrame;
    private bool _paused;
    private int _generation;
    private string? _notice;
    private bool _useBridge = true;
    private string? _saveStatus;

    internal Func<bool?>? ReadCombat { get; set; }
    private volatile LiveCombat _snapshot = new("None", "Overlay closed", null, false);
    internal LiveCombat Snapshot => _snapshot;

    public DpsViewModel(Dispatcher dispatcher)
    {
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, Tick, dispatcher)
        {
            IsEnabled = false,
        };
        ResetCommand = new RelayCommand(() =>
        {
            if (IsDemo)
            {
                _demoStart = Environment.TickCount64;
            }
            else if (UseBridge)
            {
                _bridge.Meter.Reset();
            }
            else
            {
                _generation++;
                _log.Reset();
            }

            Refresh();
        });
        ToggleDemoCommand = new RelayCommand(() =>
        {
            StopCapture();
            _demoStart = IsDemo ? null : Environment.TickCount64;
            Refresh();
        });
        SelectLogCommand = new RelayCommand(SelectLog);
        SaveFightCommand = new RelayCommand(Save);
        ShowSkills = new RelayCommand(() => Switch(1, 0));
        ShowGroup = new RelayCommand(() => Switch(2, 0));
        ShowTaken = new RelayCommand(() => Switch(3, 0));
        ShowOverview = new RelayCommand(() => Switch(0, 0));
        StopCommand = new RelayCommand(() =>
        {
            StopCapture();
            Refresh();
        });
    }

    public ICommand SelectLogCommand { get; }
    public ICommand SaveFightCommand { get; }
    public bool CanSaveFight => !IsDemo && HasDamage && !_reading.InCombat;
    public string SaveLabel => _saveStatus ?? "Save fight";
    public ICommand StopCommand { get; }
    public bool UseBridge
    {
        get => _useBridge;
        set
        {
            if (_useBridge == value)
            {
                return;
            }

            var active = _timer.IsEnabled;
            SetActive(false);
            _useBridge = value;
            UpdateBridge();
            SetActive(active);
            Refresh();
        }
    }

    public bool CanSelect => !UseBridge && !IsDemo && _region is null;
    public bool Capturing => _region is not null;
    public bool CanDemo => !UseBridge && !Capturing;
    public ICommand ToggleDemoCommand { get; }
    public ICommand ResetCommand { get; }
    public bool IsDemo => _demoStart.HasValue;
    public string DemoLabel => IsDemo ? "End demo" : "Try demo";
    public string SourceLabel => IsDemo ? "Demo  ·  Simulated damage" : UseBridge ? "ArcDPS  ·  All targets"
        : Capturing ? $"Estimated  ·  {_log.Hits} hits  ·  {_log.VisibleHits} visible" : "Tyria Companion  ·  Local OCR";
    public bool HasFeed => IsDemo || (UseBridge ? _status == BridgeStatus.Connected : Capturing && (!_paused || _log.Hits > 0));
    public bool ShowHint => !HasFeed || (Capturing && !_paused && _log.Hits == 0);
    public string Details => UseBridge || IsDemo
        ? "Average across all enemies. Opening mid-fight counts only the hits received since connecting."
        : "Estimate from English outgoing hit lines only. Fast scrolling, identical hits and unrecognized damage can change the result. Use a dark combat tab with large text. Keep the meter outside the selected area.";
    public string Rate => HasFeed && _reading.Total > 0 ? Format(_reading.Dps) : "—";
    public string Strike => Format(_reading.Strike);
    public string Condition => Format(_reading.Condition);
    public string Total => Format(_reading.Total);
    public double Share => _reading.StrikeShare;
    public bool HasDamage => HasFeed && _reading.Total > 0;
    public string Duration => $"{_reading.DurationMs / 60000:00}:{_reading.DurationMs / 1000 % 60:00}";

    public string Status => IsDemo ? "DEMO  ·  simulated hits" : !UseBridge ? LogStatus : _status switch
    {
        BridgeStatus.WaitingForGame => "Waiting for Guild Wars 2",
        BridgeStatus.WaitingForPlugin => "Waiting for ArcDPS bridge",
        BridgeStatus.Unsupported => "Unsupported plugin format",
        BridgeStatus.MultipleClients => "Multiple GW2 clients open",
        _ when _reading.InCombat => "In combat  ·  ~3s delay",
        _ when _reading.Total > 0 => "Last fight",
        _ => "Connected  ·  waiting for hits",
    };

    private string LogStatus => _paused ? "Paused  ·  return to GW2" : !Capturing ? "Combat log  ·  English"
        : _log.Uncertain ? "Estimate  ·  gaps detected"
        : _reading.InCombat ? "In combat  ·  estimated"
        : _reading.Total > 0 ? "Last fight  ·  estimated" : "Reading  ·  waiting for hits";

    public string Hint => !UseBridge ? _notice ?? (_paused
        ? "Bring GW2 to the front. If you moved or resized it, stop and select the log again."
        : Capturing ? "Only new English hit lines count. Keep the log visible and use large text."
        : "Select only your GW2 combat log. Outgoing hits are read locally. No plugins needed.") : _status switch
    {
        BridgeStatus.MultipleClients => "Run a single GW2 client to identify your character.",
        BridgeStatus.Unsupported => "Check that the ArcDPS Blish HUD plugin uses the v2 protocol.",
        _ => "Live DPS needs ArcDPS and BHUDrender v2. Open Combat archive to review an EVTC file without the bridge.",
    };

    public void SetActive(bool active)
    {
        if (active == _timer.IsEnabled)
        {
            return;
        }

        if (active)
        {
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            StopCapture();
            _demoStart = null;
        }
        UpdateBridge();
        Refresh();
    }

    private bool _practising;
    internal ArcBridge? PracticeBridge => _practising && UseBridge && _connection != null ? _bridge : null;

    internal void FollowPractice(bool active)
    {
        if (_practising == active) return;
        _practising = active;
        UpdateBridge();
    }

    private void UpdateBridge()
    {
        if (UseBridge && (_timer.IsEnabled || _practising))
        {
            if (_connection != null) return;
            _bridge = new ArcBridge();
            _connection = new CancellationTokenSource();
            _ = ListenAsync(_bridge, _connection);
        }
        else
        {
            _connection?.Cancel();
            _connection = null;
        }
    }

    private async Task ListenAsync(ArcBridge bridge, CancellationTokenSource connection)
    {
        try
        {
            await Task.Run(() => bridge.RunAsync(connection.Token), connection.Token);
        }
        catch (OperationCanceledException) when (connection.IsCancellationRequested)
        {
            // Both the meter and practice have released the loopback connection.
        }
        finally
        {
            if (ReferenceEquals(_connection, connection))
            {
                _connection = null;
            }

            connection.Dispose();
        }
    }

    private static string Format(double value) => value.ToString("N0", CultureInfo.GetCultureInfo("en-US"));

    private void StopCapture()
    {
        _generation++;
        _region = null;
        _paused = false;
        _notice = null;
        _log.Reset();
    }

    private void SelectLog()
    {
        if (!CanSelect || !_timer.IsEnabled)
        {
            return;
        }

        _notice = null;
        try
        {
            _reader ??= new CombatTextReader();
            if (!_reader.Available)
            {
                _notice = "English OCR unavailable. Check English language features in Windows.";
            }
            else if (GameLogRegion.Find() is not { } game)
            {
                _notice = "Open one GW2 window in Windowed Fullscreen, then choose Select log.";
            }
            else
            {
                var picker = new LogSelectionWindow(game);
                if (picker.ShowDialog() == true && _timer.IsEnabled && CanSelect)
                {
                    _region = picker.Selection;
                    _log.Reset();
                }
            }
        }
        catch (Exception)
        {
            _notice = "Could not select the log. Check English OCR and the GW2 window.";
        }

        Refresh();
    }

    private async void Tick(object? sender, EventArgs e)
    {
        if (_region is not { } area || _reader is not { } reader || _readingFrame)
        {
            Refresh();
            return;
        }

        var generation = _generation;
        _readingFrame = true;
        try
        {
            var now = Environment.TickCount64;
            var frame = area.Capture();
            if (frame is null)
            {
                _paused = true;
                _log.Pause(now);
            }
            else
            {
                var flag = ReadCombat?.Invoke();
                var lines = await Task.Run(() => reader.ReadAsync(frame));
                if (_generation == generation)
                {
                    _paused = !area.CanRead();
                    if (_paused)
                    {
                        _log.Pause(now);
                    }
                    else
                    {
                        _log.Observe(lines, now, flag);
                    }
                }
            }
        }
        catch (Exception)
        {
            if (_generation == generation)
            {
                StopCapture();
                _notice = "Could not read the combat log. Check Windows OCR and select the area again.";
            }
        }
        finally
        {
            _readingFrame = false;
            Refresh();
        }
    }

    private void Refresh()
    {
        var now = Environment.TickCount64;
        _status = _bridge.Status;
        if (_demoStart is { } start)
        {
            // Synthetic values live only in the presentation layer, never in the combat accumulator.
            var ms = now - start + 1000;
            _reading = new DamageReading(ms / 500 * 6610, ms / 1000 * 5740, ms, true);
        }
        else
        {
            _fight = _timer.IsEnabled && HasFeed && UseBridge ? _bridge.Meter.Snapshot(now) : null;
            _reading = _fight?.Reading ?? (!_timer.IsEnabled || !HasFeed ? default : _log.Read(now));
        }

        UpdateBreakdown();
        _snapshot = !_timer.IsEnabled ? new("None", "Overlay closed", null, false) :
            new(IsDemo ? "Simulation" : UseBridge ? "ArcDPS bridge" : "OCR estimate", Status,
                HasFeed && !IsDemo ? _reading : null, !UseBridge && (_paused || _log.Uncertain));
        RaiseAllPropertiesChanged();
    }

    public void Dispose()
    {
        FollowPractice(false);
        SetActive(false);
        _timer.Tick -= Tick;
    }
}
