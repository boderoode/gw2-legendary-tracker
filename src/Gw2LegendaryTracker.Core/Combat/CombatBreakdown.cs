namespace Gw2LegendaryTracker.Core.Combat;

// Actor zero represents the local player.
public readonly record struct CombatHit(CombatSample Sample, ulong Actor = 0, string? Character = null,
    uint Skill = 0, string? Name = null, bool Critical = false, bool Incoming = false, int Group = 0);

public sealed record SkillDamage(uint Id, string Name, bool Indirect, long Damage, int Hits,
    int Crits, long CriticalDamage, int Min, int Max)
{
    public double? CritRate => Indirect || Hits == 0 ? null : (double)Crits / Hits;
}

public sealed record PlayerDamage(ulong Actor, string Name, int Group, SkillDamage[] Skills, SkillDamage[] Taken)
{
    public long Total => Skills.Sum(s => s.Damage);
    public long Received => Taken.Sum(s => s.Damage);
}

public sealed record FightSnapshot(DamageReading Reading, PlayerDamage[] Players, long[]? Timeline = null, long[]? IncomingTimeline = null)
{
    public double Rate(long amount) => amount * 1000d / Math.Max(1000, Reading.DurationMs);
}

public sealed partial class PersonalMeter
{
    private sealed class Participant(string name, int group)
    {
        public string Name { get; } = name;
        public int Group { get; } = group;
        public Dictionary<(uint, bool), SkillDamage> Skills { get; } = [];
        public Dictionary<(uint, bool), SkillDamage> Taken { get; } = [];
    }

    private PlayerDamage[]? _ranking;
    private readonly Dictionary<int, long> _seconds = [];

    private readonly Dictionary<int, long> _receivedSeconds = [];

    private static long[]? Timeline(long duration, Dictionary<int, long> seconds)
    {
        if (duration is < 1000 or > 7200000) return null;
        var count = (int)((duration + 999) / 1000);
        var series = new long[count + 1];
        foreach (var (second, damage) in seconds)
            series[Math.Min(count, second + 1)] += damage;
        for (var i = 1; i <= count; i++) series[i] += series[i - 1];
        return series;
    }

    private readonly Dictionary<ulong, Participant> _players = [];

    private void Track(CombatHit hit)
    {
        if (!_players.TryGetValue(hit.Actor, out var player))
        {
            if (hit.Actor != 0 && _players.Count >= 50) return;
            player = new(hit.Actor == 0 ? "You" : hit.Character ?? "Unknown", hit.Group);
            _players.Add(hit.Actor, player);
        }

        _ranking = null;
        var table = hit.Incoming ? player.Taken : player.Skills;
        var indirect = hit.Sample.Kind == CombatKind.Condition;
        var key = (hit.Skill, indirect);
        var amount = hit.Sample.Amount;
        if (hit.Actor == 0 && hit.Sample.TimeMs - _start <= 7200000)
        {
            var second = (int)((hit.Sample.TimeMs - _start) / 1000);
            var series = hit.Incoming ? _receivedSeconds : _seconds;
            series[second] = series.GetValueOrDefault(second) + amount;
        }
        var crit = !indirect && hit.Critical;
        if (!table.TryGetValue(key, out var skill))
        {
            if (table.Count >= 2048) return;
            skill = new(hit.Skill, hit.Name ?? $"Skill #{hit.Skill}", indirect, 0, 0, 0, 0, amount, amount);
        }
        table[key] = skill with
        {
            Name = hit.Name ?? skill.Name, Damage = skill.Damage + amount, Hits = skill.Hits + 1,
            Crits = skill.Crits + (crit ? 1 : 0), CriticalDamage = skill.CriticalDamage + (crit ? amount : 0),
            Min = Math.Min(amount, skill.Min), Max = Math.Max(amount, skill.Max)
        };
    }

    public FightSnapshot Snapshot(long nowMs)
    {
        lock (_gate)
        {
            var reading = Read(nowMs);
            _ranking ??= _players.Select(p => new PlayerDamage(p.Key, p.Value.Name, p.Value.Group,
                p.Value.Skills.Values.OrderByDescending(s => s.Damage).ToArray(),
                p.Value.Taken.Values.OrderByDescending(s => s.Damage).ToArray()))
                .OrderByDescending(p => p.Total).ThenBy(p => p.Actor).ToArray();
            return new(reading, _ranking,
                reading.InCombat ? null : Timeline(reading.DurationMs, _seconds),
                reading.InCombat || _receivedSeconds.Count == 0 ? null : Timeline(reading.DurationMs, _receivedSeconds));
        }
    }
}
