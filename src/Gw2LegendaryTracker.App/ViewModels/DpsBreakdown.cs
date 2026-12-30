using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.ViewModels;

public sealed partial class DpsViewModel
{
    private FightSnapshot? _fight;
    private ulong _actor;
    private int _page;
    private bool _finished;
    private DateTimeOffset _endedAt;

    public ICommand ShowSkills { get; }
    public ICommand ShowGroup { get; }
    public ICommand ShowTaken { get; }
    public ICommand ShowOverview { get; }
    public bool AutoSave { get; set; }
    public bool Overview => _page == 0;
    public bool MiniGroup => _page == 2 && Rows.Count > 0;
    public string MiniValue => HasDamage ? Rate : HasFeed ? "Ready" : _status switch
    {
        BridgeStatus.WaitingForGame => "Waiting for GW2",
        BridgeStatus.MultipleClients => "Multiple clients",
        BridgeStatus.Unsupported => "Check plugin",
        _ => "Waiting for ArcDPS"
    };
    public IEnumerable<MeterRow> Leaders
    {
        get
        {
            if (!MiniGroup) return [];
            var me = Rows.FirstOrDefault(row => row.Key == 0);
            return me != null && Rows.IndexOf(me) >= 5 ? Rows.Take(4).Append(me) : Rows.Take(5);
        }
    }
    public bool LiveDetails => UseBridge && HasFeed && !IsDemo;
    public string PanelTitle { get; private set; } = "";
    public string PanelNote { get; private set; } = "";
    public ObservableCollection<MeterRow> Rows { get; } = [];

    public sealed record MeterRow(string Label, string Value, string Info, double Width, bool Indirect,
        ICommand? Open, ulong Key);

    private void Save()
    {
        if (!CanSaveFight || _saveStatus == "Saved") return;
        try
        {
            var archive = CombatArchive.Local();
            if (_fight is { } fight && UseBridge)
                archive.SaveFight(fight, _endedAt);
            else
                archive.SaveSummary(_reading, false, _endedAt);
            _saveStatus = "Saved";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _saveStatus = "Retry";
        }
        RaisePropertyChanged(nameof(SaveLabel));
    }

    private void Switch(int page, ulong actor)
    {
        _page = page;
        _actor = actor;
        Refresh();
    }

    private void UpdateBreakdown()
    {
        if (!CanSaveFight)
        {
            _saveStatus = null;
            _finished = false;
        }
        else if (!_finished)
        {
            _finished = true;
            _endedAt = DateTimeOffset.UtcNow;
        }
        if (CanSaveFight && AutoSave && LiveDetails && _saveStatus == null)
        {
            Save();
        }

        if (!LiveDetails || _fight == null)
        {
            _page = 0;
            _actor = 0;
        }
        if (Overview || _fight == null)
        {
            if (Rows.Count > 0) Rows.Clear();
            return;
        }

        var fight = _fight;
        var index = 0;
        void Put(MeterRow row)
        {
            if (index >= Rows.Count) Rows.Add(row);
            else if (Rows[index] != row) Rows[index] = row;
            index++;
        }

        var player = fight.Players.FirstOrDefault(p => p.Actor == _actor);
        if (player == null && _actor != 0) { _actor = 0; _page = 2; }
        if (_page == 2)
        {
            PanelTitle = "Group DPS";
            PanelNote = fight.Players.Length > 1 ? "Your combat window · Select a player for skills" : "Only recorded players appear here";
            var top = fight.Players.FirstOrDefault()?.Total ?? 0;
            foreach (var member in fight.Players.Where(p => p.Total > 0))
            {
                var id = member.Actor;
                var command = index < Rows.Count && Rows[index].Key == id ? Rows[index].Open : null;
                var group = member.Group > 0 ? $"G{member.Group}   ·   " : "";
                Put(new($"{index + 1}.  {member.Name}", Format(fight.Rate(member.Total)),
                    group + Format(member.Total) + " damage", (double)member.Total / top, false,
                    command ?? new RelayCommand(() => Switch(1, id)), id));
            }
        }
        else
        {
            var incoming = _page == 3;
            var skills = incoming ? player?.Taken : player?.Skills;
            var total = (incoming ? player?.Received : player?.Total) ?? 0;
            PanelTitle = incoming ? "Damage taken" : $"{player?.Name ?? "You"} · Skills";
            PanelNote = total == 0 ? "Waiting for recorded hits" :
                $"{Format(total)} damage   ·   {Format(fight.Rate(total))} / s";
            foreach (var skill in skills ?? [])
            {
                var share = (double)skill.Damage / total;
                var unit = skill.Indirect ? "tick" : "hit";
                var hits = $"{skill.Hits} {unit}{(skill.Hits == 1 ? "" : "s")}";
                if (!skill.Indirect) hits += $" · {skill.CritRate:P0} crit";
                Put(new(skill.Name, Format(skill.Damage), $"{share:P1} · {hits} · {Format(fight.Rate(skill.Damage))}/s",
                    share, skill.Indirect, null, skill.Id));
            }
        }
        while (Rows.Count > index) Rows.RemoveAt(Rows.Count - 1);
    }
}
