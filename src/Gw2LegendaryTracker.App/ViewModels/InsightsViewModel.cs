using System.IO;
using System.Text.Json;
using System.Windows.Input;
using Gw2LegendaryTracker.Core.Masteries;

namespace Gw2LegendaryTracker.App.ViewModels;

public sealed record InsightRow(MasteryInsight Insight, bool? Done, int Seconds, bool Measured, bool Planned)
{
    public string State => Done switch { true => "Collected", false => "Open", _ => "Unknown" };
    public string Duration => Measured ? $"Your time · {InsightsViewModel.Format(Seconds)}" :
        Planned ? $"Plan · {Seconds / 60} min" : $"Budget · {Seconds / 60} min";
}

public sealed class InsightsViewModel : ObservableObject
{
    private sealed record Preferences(string Expansion, int Minutes, Dictionary<int, int> Times);
    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly Dictionary<int, int> _times = [];
    private readonly bool _readOnly;
    private MasteryAccountProgress? _progress;
    private MasteryPlan? _plan;
    private MasteryInsight? _running;
    private long _start;
    private string _expansion = "Central Tyria";
    private string _zone = AllMaps;
    private string _search = "";
    private int _minutes = 5;
    private bool _openOnly;
    private const string AllMaps = "All maps";

    public InsightsViewModel(TimeProvider time, Action<string> openGuide, string? path = null)
    {
        _time = time;
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Gw2LegendaryTracker", "insight-times.json");
        StartCommand = new RelayCommand<MasteryInsight>(Start);
        StopCommand = new RelayCommand(Stop);
        CancelCommand = new RelayCommand(Cancel);
        ResetCommand = new RelayCommand<MasteryInsight>(i =>
        {
            _times.Remove(i.AchievementId);
            Save();
            Refresh();
        });
        GuideCommand = new RelayCommand<string>(openGuide);
        try
        {
            if (File.Exists(_path))
            {
                var prefs = JsonSerializer.Deserialize<Preferences>(File.ReadAllBytes(_path));
                if (prefs?.Times == null) throw new JsonException();
                if (Expansions.Contains(prefs.Expansion)) _expansion = prefs.Expansion;
                if (Budgets.Contains(prefs.Minutes)) _minutes = prefs.Minutes;
                _times = prefs.Times.Where(t => t.Value is > 0 and <= 86400).ToDictionary();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _readOnly = true;
            Notice = "Could not read local times. Changes are temporary.";
        }
        ChangeMaps();
    }

    public IReadOnlyList<string> Expansions { get; } = ["Central Tyria", "Heart of Thorns", "Path of Fire", "Icebrood Saga",
        "End of Dragons", "Secrets of the Obscure", "Janthir Wilds", "Visions of Eternity"];
    public IReadOnlyList<int> Budgets { get; } = [1, 2, 3, 5, 10, 15, 20, 30, 45, 60];
    public IReadOnlyList<string> Maps { get; private set; } = [];
    public IReadOnlyList<InsightRow> Rows { get; private set; } = [];
    public string Summary { get; private set; } = "";
    public string Estimate { get; private set; } = "";
    public string Notice { get; private set; } = "";
    public string Source => _progress == null ? "Sync with progression access to check your account." :
        $"Account snapshot · {_progress.CapturedUtc.ToLocalTime():g}";
    public bool Empty => Rows.Count == 0;
    public bool Running => _running != null;
    public bool CanStart => !Running;
    public string TimerText => _running == null ? "" : $"{_running.Name} · {Format(Elapsed)}";
    private int Elapsed => (int)Math.Clamp(_time.GetElapsedTime(_start).TotalSeconds, 0, 86400);
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand GuideCommand { get; }

    public string Expansion
    {
        get => _expansion;
        set
        {
            if (value == _expansion || !Expansions.Contains(value)) return;
            _expansion = value;
            _search = "";
            Save();
            ChangeMaps();
        }
    }

    public string Zone
    {
        get => _zone;
        set { if (value != _zone && Maps.Contains(value)) { _zone = value; Refresh(); } }
    }

    public int Minutes
    {
        get => _minutes;
        set { if (_minutes != value && Budgets.Contains(value)) { _minutes = value; Save(); Refresh(); } }
    }

    public bool OpenOnly
    {
        get => _openOnly;
        set { if (_openOnly != value) { _openOnly = value; Refresh(); } }
    }

    public string Search
    {
        get => _search;
        set { if (_search != value) { _search = value; Refresh(); } }
    }

    public void Update(MasteryAccountProgress? progress, MasteryPlan? plan = null)
    {
        if (ReferenceEquals(_progress, progress) && ReferenceEquals(_plan, plan)) return;
        _progress = progress;
        _plan = plan;
        Refresh();
    }

    private void ChangeMaps()
    {
        Maps = MasteryInsight.All.Where(i => i.Expansion == Expansion).Select(i => i.Zone).Distinct().Order().Prepend(AllMaps).ToArray();
        _zone = AllMaps;
        Refresh();
    }

    private void Refresh()
    {
        var estimates = (_plan?.AllSteps ?? []).Where(s => s.AchievementId.HasValue && s.EstimatedMinutes is > 0 and <= 1440)
            .GroupBy(s => s.AchievementId!.Value).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().EstimatedMinutes!.Value * 60);
        var all = MasteryInsight.All.Where(i => i.Expansion == Expansion).Select(i =>
        {
            var measured = _times.TryGetValue(i.AchievementId, out var seconds);
            var planned = !measured && estimates.TryGetValue(i.AchievementId, out seconds);
            return new InsightRow(i, i.Collected(_progress), measured || planned ? seconds : Minutes * 60, measured, planned);
        }).ToArray();
        Summary = _progress == null ? $"{all.Length} insights · progress unknown" :
            $"{all.Count(r => r.Done == true)} / {all.Length} collected · {all.Count(r => r.Done == false)} open";
        var term = Search.Trim();
        Rows = all.Where(r => (Zone == AllMaps || Zone == r.Insight.Zone) && (!OpenOnly || r.Done != true)
            && (r.Insight.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || r.Insight.Zone.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(r => r.Insight.Zone).ThenBy(r => r.Insight.Title).ToArray();
        var remaining = Rows.Where(r => r.Done != true).ToArray();
        Estimate = $"{Rows.Count} shown · {(_progress == null ? "All shown" : "Remaining")} ≈ {Format(remaining.Sum(r => r.Seconds))} · {remaining.Count(r => r.Measured)} timed";
        RaiseAllPropertiesChanged();
    }

    internal static string Format(int seconds) => seconds >= 3600 ? $"{seconds / 3600} h {seconds / 60 % 60} min" :
        seconds % 60 == 0 ? $"{seconds / 60} min" : $"{seconds / 60}m {seconds % 60:00}s";

    private void Start(MasteryInsight insight)
    {
        if (Running) return;
        _running = insight;
        _start = _time.GetTimestamp();
        RaiseAllPropertiesChanged();
    }

    private void Stop()
    {
        if (_running == null) return;
        _times[_running.AchievementId] = Math.Max(1, Elapsed);
        Save();
        Cancel();
        Refresh();
    }

    public void Cancel()
    {
        _running = null;
        RaiseAllPropertiesChanged();
    }

    public void Tick() => RaisePropertyChanged(nameof(TimerText));

    private void Save()
    {
        if (_readOnly) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            var temp = _path + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Preferences(Expansion, Minutes, _times)));
            File.Move(temp, _path, true);
            Notice = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "Could not save your timing preferences.";
        }
    }
}
