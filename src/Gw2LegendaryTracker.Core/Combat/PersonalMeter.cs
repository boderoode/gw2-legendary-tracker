namespace Gw2LegendaryTracker.Core.Combat;

public enum CombatKind { Enter, Exit, Strike, Condition }

public readonly record struct CombatSample(long TimeMs, CombatKind Kind, int Amount, ulong EventId = 0);

public readonly record struct DamageReading(long Strike, long Condition, long DurationMs, bool InCombat)
{
    public long Total => Strike + Condition;
    public double Dps => Total * 1000d / Math.Max(1000, DurationMs);
    public double StrikeShare => Total == 0 ? 0 : (double)Strike / Total;
}

/// <summary>Personal outgoing damage to all enemies, including attributed pets and barrier damage.
/// Game time determines final DPS. Local monotonic time only advances the display between callbacks.</summary>
public sealed partial class PersonalMeter
{
    private readonly Lock _gate = new();
    private readonly HashSet<ulong> _seen = [];
    private readonly Queue<ulong> _recent = [];
    private long _start;
    private long _last;
    private long _received;
    private long _strike;
    private long _condition;
    private bool _active;
    private bool _sawEnter;

    public void Add(CombatSample sample, long nowMs) => Record(new(sample), nowMs);

    public void Record(CombatHit hit, long nowMs)
    {
        var sample = hit.Sample;
        lock (_gate)
        {
            if (sample.TimeMs < 0 || sample.TimeMs < _start ||
                (sample.Kind is CombatKind.Strike or CombatKind.Condition && sample.Amount <= 0))
            {
                return;
            }

            // Arc can deliver callbacks out of order. An id of zero is explicitly unordered.
            if (sample.EventId != 0)
            {
                if (!_seen.Add(sample.EventId))
                {
                    return;
                }

                _recent.Enqueue(sample.EventId);
                if (_recent.Count > 4096)
                {
                    _seen.Remove(_recent.Dequeue());
                }
            }

            if (hit.Actor != 0 || hit.Incoming)
            {
                if ((_active || (_last > 0 && sample.TimeMs <= _last)) &&
                    sample.Kind is CombatKind.Strike or CombatKind.Condition)
                    Track(hit);
                return;
            }

            if (sample.Kind == CombatKind.Exit)
            {
                if (_active && sample.TimeMs >= _last)
                {
                    _active = false;
                    _last = sample.TimeMs;
                }

                return;
            }

            if (!_active && sample.TimeMs <= _last && _last > 0)
            {
                // A late hit belongs to the completed fight.
                if (sample.Kind != CombatKind.Enter)
                {
                    Count(hit);
                }

                return;
            }

            // Changing maps or characters can drop the previous exit callback.
            if (!_active || (sample.Kind == CombatKind.Enter && sample.TimeMs > _last) ||
                (!_sawEnter && sample.TimeMs - _last >= 15000))
            {
                _ranking = null;
                _players.Clear();
                _seconds.Clear();
                _receivedSeconds.Clear();
                _strike = _condition = 0;
                _start = _last = sample.TimeMs;
                _active = true;
                _sawEnter = false;
            }

            _sawEnter |= sample.Kind == CombatKind.Enter;
            if (sample.TimeMs >= _last)
            {
                _received = nowMs;
                _last = sample.TimeMs;
            }

            Count(hit);
        }
    }

    private void Count(CombatHit hit)
    {
        var sample = hit.Sample;
        if (sample.Kind is CombatKind.Strike or CombatKind.Condition) Track(hit);
        if (sample.Kind == CombatKind.Strike)
        {
            _strike += sample.Amount;
        }
        else if (sample.Kind == CombatKind.Condition)
        {
            _condition += sample.Amount;
        }
    }

    public DamageReading Read(long nowMs)
    {
        lock (_gate)
        {
            var elapsed = Math.Max(0, nowMs - _received);
            // A connection made mid-fight can miss the enter event and sometimes the exit.
            if (!_sawEnter && elapsed >= 15000)
            {
                _active = false;
            }

            return new(_strike, _condition, _last - _start + (_active ? elapsed : 0), _active);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _start = _last = _received = _strike = _condition = 0;
            _active = _sawEnter = false;
            _ranking = null;
            _players.Clear();
            _seconds.Clear();
            _receivedSeconds.Clear();
            _seen.Clear();
            _recent.Clear();
        }
    }
}
