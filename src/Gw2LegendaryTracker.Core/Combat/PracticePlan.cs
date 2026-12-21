using System.Globalization;
using System.Text.Json;

namespace Gw2LegendaryTracker.Core.Combat;

public sealed record PracticeStep(int Id, string Name, int TimeMs, string Slot = "", bool Auto = false)
{
    public int? FlipSkill { get; init; }
    public int? ToolbeltSkill { get; init; }
    public string DefaultKey => Slot switch
    {
        "Weapon_1" or "Weapon_2" or "Weapon_3" or "Weapon_4" or "Weapon_5" => Slot[^1].ToString(),
        "Profession_1" or "Profession_2" or "Profession_3" or "Profession_4" or "Profession_5" or "Profession_6" or "Profession_7" =>
            "F" + Slot[^1],
        "Heal" => "6",
        "Elite" => "0",
        _ => ""
    };
}

public sealed record PracticePlan(string Title, string Source, PracticeStep[] Steps, Dictionary<int, string> Bindings)
{
    public string Key(PracticeStep step) => Bindings.GetValueOrDefault(step.Id, step.DefaultKey);
    public string? Guide { get; init; }
    public PracticeStep[] Utilities { get; init; } = [];
    public int[] Morphs { get; init; } = [];
    public Dictionary<int, SkillLesson> Lessons { get; init; } = [];
    public int? HealToolbelt { get; init; }
    public string? ReportId { get; init; }

    public static PracticePlan Manual(string title, string input)
    {
        var steps = new List<PracticeStep>();
        var keys = new Dictionary<int, string>();
        var time = 0;
        foreach (var line in input.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split('|', StringSplitOptions.TrimEntries);
            if (fields.Length != 3 || fields[0].Length is 0 or > 20 || fields[1].Length is 0 or > 100 ||
                !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var duration) ||
                duration is < 50 or > 60000 || steps.Count >= 1000)
                throw new InvalidDataException($"Step {steps.Count + 1} needs Key | Skill | Delay in ms (50–60000). Maximum 1000 steps.");
            var id = -1 - steps.Count;
            keys[id] = fields[0];
            steps.Add(new(id, fields[1], time, "Manual"));
            time += duration;
        }
        if (steps.Count == 0) throw new InvalidDataException("Add at least one step.");
        return new(title, "Manual", steps.ToArray(), keys) { LastDelayMs = time - steps[^1].TimeMs };
    }

    public int LastDelayMs { get; init; } = 1000;
}

public sealed partial class FightReport
{
    public PracticePlan Practice(int player, int phase)
    {
        if ((uint)player >= Players.Count || (uint)phase >= Phases.Count)
            throw new InvalidDataException("Select a player and phase first.");
        var start = _root.Field("phases").At(phase).Number("start") ?? 0;
        var end = _root.Field("phases").At(phase).Number("end") ?? _root.Number("durationMS") ?? 0;
        var steps = new List<PracticeStep>();
        foreach (var entry in _root.Field("players").At(player).Field("rotation").Items())
        {
            if (entry.Number("id") is not double key || key <= 0 || key > int.MaxValue || key != Math.Truncate(key)) continue;
            var id = (int)key;
            var skill = _root.Field("skillMap").Field("s" + id.ToString(CultureInfo.InvariantCulture));
            bool Flag(string field) => skill.Field(field).ValueKind == JsonValueKind.True;
            if (Flag("isTraitProc") || Flag("isUnconditionalProc") || Flag("isGearProc")) continue;
            var name = skill.Label("name");
            foreach (var cast in entry.Field("skills").Items())
            {
                if (cast.Number("castTime") is not double at || at < start || at >= end || at - start > 7200000) continue;
                if (steps.Count >= 25000) throw new InvalidDataException("Choose a shorter phase for practice.");
                steps.Add(new(id, name.Length == 0 ? $"Skill #{id}" : name, (int)(at - start),
                    Flag("isSwap") ? "Swap" : "", Flag("autoAttack")));
            }
        }
        if (steps.Count == 0) throw new InvalidDataException("No casts in this phase. Use a full Elite Insights report or enter your own steps.");
        var profession = _root.Field("players").At(player).Label("profession");
        return new($"{profession} · {Name} · {Phases[phase]}", Date, steps.OrderBy(step => step.TimeMs).ToArray(), []);
    }
}

/// <summary>Elapsed time advances the reference only. No observation or injection of game inputs.</summary>
public sealed class PracticeClock
{
    private readonly double[] _offsets;
    private double _elapsed;
    private long _last;
    private readonly double _period;
    public int Index { get; private set; }
    public int First { get; }
    public int Last { get; }
    public bool Loop { get; set; }
    public double Speed { get; private set; } = 1;
    public bool Playing { get; private set; }
    public bool Follow { get; set; }
    public bool WaitingForWeapon { get; set; }
    private bool _checkRecharge = true;
    private long? _lastRecharge;
    public bool WaitingForRecharge => _lastRecharge.HasValue;

    // Only a timer already present on entry should block a cue. A new timer
    // appearing mid-cue can be evidence that the player just used the skill.
    public void ObserveRecharge(bool cooling, long now)
    {
        if (!Playing || Follow || WaitingForWeapon)
        {
            ResetRecharge();
            return;
        }
        if (!_checkRecharge && !WaitingForRecharge) return;
        if (WaitingForRecharge) _last = Math.Max(_last, now);
        _checkRecharge = false;
        _lastRecharge = cooling ? now : null;
    }

    private void ResetRecharge()
    {
        _checkRecharge = true;
        _lastRecharge = null;
    }
    public bool Finished { get; private set; }
    public int? Next => Index < Last ? Index + 1 : Loop ? First : null;

    private readonly bool _paced;
    public PracticeClock(PracticeStep[] steps, int first, int last, int lastDelayMs, bool paced = false)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (first < 0 || first >= steps.Length || last < first || last >= steps.Length)
            throw new ArgumentOutOfRangeException(nameof(first));
        First = Index = first;
        _paced = paced;
        var minimum = paced ? 600 : 1;
        Last = last;
        _offsets = new double[last - first + 1];
        for (var i = first + 1; i <= last; i++)
            _offsets[i - first] = _offsets[i - first - 1] + Math.Max(minimum, steps[i].TimeMs - steps[i - 1].TimeMs);
        _period = _offsets[^1] + Math.Max(minimum, last + 1 < steps.Length ? steps[last + 1].TimeMs - steps[last].TimeMs : lastDelayMs);
    }

    public void Seek(int position, long now)
    {
        ResetRecharge();
        Index = Math.Clamp(position, First, Last);
        _elapsed = _offsets[Index - First];
        _last = now;
        Finished = false;
    }

    public void SetSpeed(double speed, long now)
    {
        if (!double.IsFinite(speed) || speed is < 0.25 or > 2) throw new ArgumentOutOfRangeException(nameof(speed));
        Tick(now);
        Speed = speed;
    }

    public void Play(long now)
    {
        ResetRecharge();
        if (Finished) Seek(First, now);
        _last = now;
        Playing = true;
    }

    public void Pause(long now)
    {
        Tick(now);
        ResetRecharge();
        Playing = false;
    }

    public void Advance(long now)
    {
        if (Finished) return;
        if (Next is int position) Seek(position, now);
        else
        {
            Playing = false;
            Finished = true;
        }
    }

    public void Tick(long now)
    {
        if (Follow || !Playing || now <= _last) return;
        if (WaitingForWeapon) { _last = now; return; }
        if (_lastRecharge is long seen)
        {
            _last = Math.Max(_last, Math.Min(now, seen + HudCooldowns.LifetimeMs));
            if (now <= seen + HudCooldowns.LifetimeMs) return;
            _lastRecharge = null;
        }
        _elapsed += (now - _last) * Speed;
        _last = now;
        // A slow frame must not skip the next instruction in paced practice.
        if (_paced && _elapsed >= (Index < Last ? _offsets[Index + 1 - First] : _period))
        {
            Advance(now);
            return;
        }
        if (_elapsed >= _period && !Loop)
        {
            Index = Last;
            Playing = false;
            Finished = true;
            return;
        }
        var wrapped = _elapsed >= _period;
        _elapsed %= _period;
        var index = Array.BinarySearch(_offsets, _elapsed);
        var previous = Index;
        Index = First + (index < 0 ? ~index - 1 : index);
        if (wrapped || previous != Index) ResetRecharge();
    }
}
