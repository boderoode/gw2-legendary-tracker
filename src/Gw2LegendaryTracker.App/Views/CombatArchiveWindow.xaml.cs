using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;
using Microsoft.Win32;

namespace Gw2LegendaryTracker.App.Views;

public partial class CombatArchiveWindow : Window
{
    private readonly CombatArchive _archive = CombatArchive.Local();
    private List<ArchiveEntry> _entries = [];
    private HashSet<string> _marks = [];
    private FightReport? _fight;
    private ArchiveEntry? _entry;
    private int _version;
    private (FightReport Report, int Player, int Phase, string Id)? _reference;
    private CancellationTokenSource? _previousSearch;
    private Breakdown? _trend;

    private async void PreviousPull(object sender, RoutedEventArgs e)
    {
        if (_fight is not { } current || _entry is not { } entry) return;
        var player = Player.SelectedIndex;
        var phase = Phase.SelectedIndex;
        if (player < 0 || phase < 0) return;
        using var search = new CancellationTokenSource();
        _previousSearch = search;
        Previous.IsEnabled = false;
        Hint.Text = "Looking for the same encounter, player, profession and phase…";
        try
        {
            var match = await Task.Run(() => _archive.FindPrevious(entry, current, player, phase, search.Token), search.Token);
            if (search.IsCancellationRequested || _closed) return;
            if (match == null)
            {
                Hint.Text = "No matching earlier pull. The current reference is unchanged.";
                return;
            }
            _reference = (match.Report, match.Player, match.Phase, match.Entry.Id);
            _trend = match.Recent;
            ChangeSection(null, null);
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested) { }
        catch (Exception ex) when (IsFileError(ex)) { Hint.Text = "Could not read the previous pull."; }
        finally
        {
            _previousSearch = null;
            Previous.IsEnabled = true;
        }
    }

    private void SetReference(object sender, RoutedEventArgs e)
    {
        _previousSearch?.Cancel();
        if (_fight == null || _entry == null || Player.SelectedIndex < 0 || Phase.SelectedIndex < 0) return;
        _reference = (_fight, Player.SelectedIndex, Phase.SelectedIndex, _entry.Id);
        _trend = null;
        ChangeSection(null, null);
    }

    internal CombatArchiveWindow(Services.CombatMonitor monitor)
    {
        _monitor = monitor;
        InitializeComponent();
        _monitor.Changed += MonitorChanged;
        MonitorChanged(false);
        UpdateParserLabel();
        Section.SelectedIndex = 0;
        ShowExample();
        Loaded += (_, _) => RefreshHistory(null);
        Activated += (_, _) =>
        {
            if (!IsLoaded || !IsEnabled) return;
            try
            {
                if (_archive.ListReports().Count != _entries.Count) RefreshHistory(_entry?.Id, preserveSelection: true);
            }
            catch (Exception ex) when (IsFileError(ex)) { Count.Text = "Archive unavailable"; }
        };
    }

    private void RefreshHistory(string? id, bool preserveSelection = false)
    {
        try
        {
            var updated = _archive.ListReports();
            if (preserveSelection && _entries.SequenceEqual(updated)) return;
            _entries = updated;
            if (preserveSelection && _entry != null && History.SelectedItem is ArchiveEntry selected)
            {
                History.SelectionChanged -= OpenFight;
                try
                {
                    Filter(null, null);
                    History.SelectedItem = selected;
                }
                finally { History.SelectionChanged += OpenFight; }
                return;
            }
            Search.Clear();
            Filter(null, null);
            History.SelectedItem = _entries.FirstOrDefault(e => e.Id == id) ?? _entries.FirstOrDefault();
        }
        catch (Exception ex) when (IsFileError(ex)) { Error(ex.Message); }
    }

    private void Filter(object? sender, TextChangedEventArgs? e)
    {
        var query = Search.Text.Trim();
        var rows = _entries.Where(x => (x.Name + " " + x.Caption).Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        History.ItemsSource = rows;
        Count.Text = $"{rows.Count} fights   ·   Search by name or date";
    }

    private static bool IsFileError(Exception ex) => ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException;
    private void Error(string text) => MessageBox.Show(this, text, "Combat archive", MessageBoxButton.OK, MessageBoxImage.Warning);

    private async void Import(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = "Combat reports|*.json;*.evtc;*.zevtc;*.evtc.zip", Multiselect = true };
        if (picker.ShowDialog(this) != true) return;
        var files = picker.FileNames;
        var failures = new List<string>();
        string? selected = null;
        IsEnabled = false;
        try
        {
            foreach (var file in files)
            {
                try
                {
                    SourceStatus.Text = $"Reading {Path.GetFileName(file)}";
                    var item = await Task.Run(() => _archive.Import(file));
                    selected ??= item.Id;
                }
                catch (Exception ex) when (IsFileError(ex))
                {
                    failures.Add(Path.GetFileName(file) + "   ·   " + ex.Message);
                }
            }
        }
        finally { IsEnabled = true; SourceStatus.Text = _monitor.Status; }

        if (selected is not null) RefreshHistory(selected);
        if (failures.Count > 0) Error("Could not import these files. Choose Elite Insights JSON or revision 1 EVTC up to 128 MB uncompressed.\n" + string.Join("\n", failures.Take(10)));
    }

    private async void OpenFight(object sender, SelectionChangedEventArgs e)
    {
        _previousSearch?.Cancel();
        var version = ++_version;
        if (History.SelectedItem is not ArchiveEntry entry) return;
        RemoveButton.IsEnabled = false;
        try
        {
            var data = await Task.Run(() => (_archive.Load(entry.Id), _archive.Marks(entry.Id)));
            if (version == _version) Display(data.Item1, entry, data.Item2);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            if (version == _version) { ShowExample(); Error(ex.Message); }
        }
    }

    private async void PracticeRotation(object sender, RoutedEventArgs e)
    {
        if (Owner is MainWindow main && _fight != null && _entry != null)
            await main.OpenPractice().ImportAsync(_fight, Player.SelectedIndex, Phase.SelectedIndex, _entry.Id);
    }

    private void Example(object sender, RoutedEventArgs e) => ShowExample();

    private void ShowExample()
    {
        History.SelectedIndex = -1;
        Display(new FightReport(JsonSerializer.Deserialize<JsonElement>(Sample)), null, []);
    }

    private void Display(FightReport fight, ArchiveEntry? entry, HashSet<string> marks)
    {
        _entry = entry;
        _marks = marks;
        _fight = null;
        RemoveButton.IsEnabled = entry is not null;
        FightName.Text = fight.Name;
        Subtitle.Text = entry is null ? "EXAMPLE   ·   Simulated fight   ·   Changes are temporary" :
            entry.Caption + "   ·   " + fight.Source + (fight.IsSummary ? "   ·   Totals only" : fight.IsEvtc ? "   ·   No pet, boon or phase reconstruction" : "");
        Player.ItemsSource = fight.Players;
        Player.SelectedIndex = fight.Recorder;
        Phase.ItemsSource = fight.Phases;
        Phase.SelectedIndex = 0;
        Target.ItemsSource = fight.Targets;
        Target.SelectedIndex = 0;
        _fight = fight;
        Analyze(null, null);
    }

    private void Analyze(object? sender, SelectionChangedEventArgs? e)
    {
        _trend = null;
        _previousSearch?.Cancel();
        if (_fight is null || Player.SelectedIndex < 0 || Phase.SelectedIndex < 0 || Target.SelectedIndex < 0) return;
        DataContext = _fight.Analyze(Player.SelectedIndex, Phase.SelectedIndex, Target.SelectedIndex);
        Practice.IsEnabled = _entry != null && _fight.Measurements(Player.SelectedIndex, Phase.SelectedIndex, 0).Rotation.ValueKind == JsonValueKind.Array;
        ChangeSection(null, null);
    }

    private string MarkKey(Breakdown row) => $"{Player.SelectedIndex}-{Phase.SelectedIndex}-{row.Key}";

    private void ChangeSection(object? sender, SelectionChangedEventArgs? e)
    {
        if (DataContext is not FightAnalysis a) return;
        ComparisonTools.Visibility = Section.SelectedIndex == 5 ? Visibility.Visible : Visibility.Collapsed;
        if (Section.SelectedIndex != 5) _previousSearch?.Cancel();
        Previous.Visibility = _entry?.Started != null && _fight is { IsBridge: false, IsSummary: false }
            ? Visibility.Visible : Visibility.Collapsed;
        ReferenceLabel.Text = _reference is { } selected
            ? $"Reference   ·   {selected.Report.Name}   ·   {selected.Report.Date}   ·   {selected.Report.Players[selected.Player]}   ·   {selected.Report.Phases[selected.Phase]}"
            : "Select a saved reference fight, player and phase first.";
        var marked = a.Incoming.Where(x => _marks.Contains(MarkKey(x))).Sum(x => x.Value);
        (IReadOnlyList<Breakdown> rows, string hint) = Section.SelectedIndex switch
        {
            1 => (a.Opportunities.OrderByDescending(row => row.Key == "interval").ToArray(), "Review failed strikes, gaps of 3 s or more and the largest incoming spike. Select a timestamp for context."),
            2 => (a.Boons, "Received boon coverage across the phase. Unreported boons are omitted."),
            3 => (a.Incoming, $"All sources   ·   {marked:N0} marked avoidable by you. A mark covers every hit of this skill in this phase."),
            4 => (a.Mechanics, "Reported player events with timestamps from the start of the fight."),
            5 when _reference is { } same && _entry?.Id == same.Id && Player.SelectedIndex == same.Player && Phase.SelectedIndex == same.Phase =>
                (Array.Empty<Breakdown>(), "Reference selected. Choose another fight, player or phase to compare."),
            5 when _reference is { } r && _fight != null && _entry != null =>
                (_fight.Compare(Player.SelectedIndex, Phase.SelectedIndex, r.Report, r.Player, r.Phase),
                "All targets · Selected / reference · Up to five largest DPS differences for shared skills."),
            5 => (Array.Empty<Breakdown>(), "Use Previous pull on a dated encounter or select a saved fight as your reference."),
            _ => (a.Skills, "Select a skill for hit details. Target filters apply to outgoing damage only."),
        };
        if (Section.SelectedIndex == 5 && _trend != null && rows.Count > 0)
            rows = rows.Prepend(_trend).ToArray();
        Hint.Text = hint;
        Rows.ItemsSource = Section.SelectedIndex == 3
            ? rows.Select(x => _marks.Contains(MarkKey(x)) ? x with { Name = "✓  " + x.Name } : x).ToList()
            : rows;
        Rows.SelectedIndex = rows.Count == 0 ? -1 : 0;
        SelectRow(null, null);
    }

    private void SelectRow(object? sender, SelectionChangedEventArgs? e)
    {
        var row = Rows.SelectedItem as Breakdown;
        DetailName.Text = row?.Name ?? "No entries";
        Detail.Text = row?.Detail ?? "No matching records for this selection. Missing report data is not a zero measurement.";
        Mark.Visibility = Section.SelectedIndex == 3 && row is not null ? Visibility.Visible : Visibility.Collapsed;
        Mark.Content = row is not null && _marks.Contains(MarkKey(row)) ? "Remove mark" : "Mark avoidable";
    }

    private void ToggleMark(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Breakdown row || Section.SelectedIndex != 3) return;
        var key = MarkKey(row);
        var index = Rows.SelectedIndex;
        var updated = new HashSet<string>(_marks, StringComparer.Ordinal);
        if (!updated.Add(key)) updated.Remove(key);
        try
        {
            if (_entry is not null) _archive.SaveMarks(_entry.Id, updated);
            _marks = updated;
            ChangeSection(null, null);
            Rows.SelectedIndex = index;
        }
        catch (Exception ex) when (IsFileError(ex)) { Error(ex.Message); }
    }

    private void Remove(object sender, RoutedEventArgs e)
    {
        if (_entry is not { } entry || MessageBox.Show(this, $"Remove the local copy of {entry.Name} and its marks? The original file stays in place.",
            "Combat archive", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            _archive.Remove(entry.Id);
            if (_reference?.Id == entry.Id) _reference = null;
            ShowExample();
            RefreshHistory(null);
        }
        catch (Exception ex) when (IsFileError(ex)) { Error(ex.Message); }
    }

    private const string Sample = """
    {
      "fightName":"Training encounter", "players":[{"name":"Sample player","profession":"Engineer",
      "dpsAll":[{"damage":252000,"dps":21000}],"defenses":[{"damageTaken":8400}],
      "damage1S":[[0,30000,60000,90000,120000,120000,120000,120000,150000,180000,210000,231000,252000]],
      "totalDamageDist":[[
        {"id":1,"totalDamage":116000,"hits":12,"connectedHits":10,"crit":8,"min":4200,"max":16900,"critDamage":104000,"invulned":2},
        {"id":737,"indirectDamage":true,"totalDamage":72000,"hits":12,"connectedHits":12,"min":5000,"max":7000},
        {"id":2,"totalDamage":40000,"hits":8,"connectedHits":8,"crit":6,"min":2500,"max":6500,"critDamage":34000},
        {"id":3,"totalDamage":24000,"hits":5,"connectedHits":4,"crit":2,"min":3500,"max":8500,"missed":1}]],
      "rotation":[{"id":1,"skills":[{"castTime":300},{"castTime":8800}]}],
      "buffUptimes":[{"id":1187,"buffData":[{"uptime":75}],"states":[[0,1],[4000,0],[7000,1]]},{"id":30328,"buffData":[{"uptime":87}]},{"id":740,"buffData":[{"presence":99,"uptime":22}]},{"id":725,"buffData":[{"uptime":91}]}],
      "totalDamageTaken":[[{"id":4,"totalDamage":7200,"hits":2,"connectedHits":2,"min":3200,"max":4000},{"id":5,"totalDamage":1200,"hits":1,"connectedHits":1}]]}],
      "phases":[{"name":"Full fight","start":0,"end":12000}],
      "mechanics":[{"name":"Shockwave","description":"Jump over the expanding ring.","mechanicsData":[{"actor":"Sample player","time":4500},{"actor":"Sample player","time":6900}]}],
      "skillMap":{"s1":{"name":"Grenade Barrage"},"s2":{"name":"Blunderbuss"},"s3":{"name":"Jump Shot"},"s4":{"name":"Shockwave"},"s5":{"name":"Pulse"}},"buffMap":{"b737":{"name":"Burning"}}
    }
    """;
}
