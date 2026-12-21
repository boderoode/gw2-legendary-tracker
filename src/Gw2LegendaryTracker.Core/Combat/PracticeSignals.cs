namespace Gw2LegendaryTracker.Core.Combat;

/// <summary>Local observation times only. A damage burst or a timer onset is evidence, not a cast ID.</summary>
public sealed class PracticeSignals
{
    private readonly Dictionary<string, Slot> _slots = [];
    private sealed class Slot
    {
        public int Empty;
        public long Last;
        public long Candidate;
        public long BlockedUntil;
        public decimal Previous;
    }

    public void Clear() => _slots.Clear();

    // Require two clear frames before a new timer. A timer that was already running when
    // practice started (or the skill bar returned) cannot advance the practice sequence.
    public long Observe(string slot, string? raw, decimal? confirmed, long now)
    {
        if (!_slots.TryGetValue(slot, out var s) || now - s.Last > HudCooldowns.LifetimeMs || now <= s.Last)
            _slots[slot] = s = new Slot();
        s.Last = now;
        if (!HudCooldowns.TrySeconds(raw, out var value))
        {
            s.Empty = Math.Min(2, s.Empty + 1);
            s.Candidate = 0;
            return 0;
        }
        if (s.Empty >= 2 && now >= s.BlockedUntil) s.Candidate = now;
        else if (value > s.Previous || s.Previous - value > 2) s.Candidate = 0;
        s.Empty = 0;
        s.Previous = value;
        if (!confirmed.HasValue) return 0;
        var onset = s.Candidate;
        s.Candidate = 0;
        // A brief OCR gap during a countdown must not create another onset.
        s.BlockedUntil = now + (long)(confirmed.Value * 650);
        return onset;
    }
}

/// <summary>Remember only the first personal direct hit after a quiet interval for each skill.</summary>
public sealed class PracticeStrikes
{
    private readonly Dictionary<uint, (long First, long Last)> _hits = [];

    public void Record(uint skill, long now)
    {
        if (skill == 0) return;
        lock (_hits)
        {
            if (_hits.Count >= 512 && !_hits.ContainsKey(skill)) _hits.Clear();
            _hits[skill] = _hits.TryGetValue(skill, out var last) && now - last.Last <= 1500
                ? (last.First, now) : (now, now);
        }
    }

    public bool Matches(int skill, long after, long now)
    {
        if (skill <= 0) return false;
        lock (_hits)
            return _hits.TryGetValue((uint)skill, out var hit) && hit.First > after &&
                now - hit.First is >= 0 and <= HudCooldowns.LifetimeMs;
    }
}
