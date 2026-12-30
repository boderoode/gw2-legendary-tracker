using System.Globalization;
using System.Text.RegularExpressions;

namespace Gw2LegendaryTracker.Core.Combat;

/// <summary>Estimates personal outgoing damage from successive snapshots of the English combat tab.
/// We keep only damage tokens, never the chat text, account names or screenshots.</summary>
public sealed partial class CombatLogMeter
{
    private readonly record struct Hit(int Amount, CombatKind Kind);

    private readonly PersonalMeter _meter = new();
    private Hit[]? _previous;
    private bool? _combat;
    private long? _lastHit;
    private long _start;
    private bool _running;

    public int Hits { get; private set; }
    public bool Uncertain { get; private set; }
    public int VisibleHits { get; private set; }

    public DamageReading Read(long now) => _meter.Read(now);

    public void Reset()
    {
        _meter.Reset();
        _previous = null;
        _lastHit = null;
        _combat = null;
        _running = Uncertain = false;
        Hits = VisibleHits = 0;
    }

    public void Pause(long now)
    {
        if (_running)
        {
            Uncertain = true;
            Finish(now);
        }

        _previous = null;
        _combat = null;
    }

    public void Observe(IEnumerable<string> lines, long now, bool? inCombat)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var hits = new List<Hit>();
        string? pending = null;
        foreach (var line in lines)
        {
            var hit = TryParse(line);
            if (hit is null && pending is not null && line.Length < 240 &&
                !line.Contains("you", StringComparison.OrdinalIgnoreCase) && !line.Contains(':', StringComparison.Ordinal))
            {
                hit = TryParse(pending + " " + line);
            }

            pending = hit is null && line.Length < 240 && line.Contains("You ", StringComparison.OrdinalIgnoreCase)
                ? line : null;
            if (hit is { } recognized)
            {
                hits.Add(recognized);
            }
        }

        VisibleHits = hits.Count;
        var entering = inCombat == true && _combat == false;
        var leaving = inCombat == false && _combat == true;
        if (inCombat.HasValue)
        {
            _combat = inCombat;
        }

        if (entering && !_running)
        {
            Begin(now);
        }

        if (_previous is null)
        {
            // The chat tab can contain hits from hours ago. Only count subsequent changes.
            _previous = hits.ToArray();
            return;
        }

        if (hits.Count > 0)
        {
            var overlap = FindOverlap(_previous, hits);
            if (overlap < 0)
            {
                // No common lines. Re-anchor without replaying the entire visible log.
                if (!IsSubsequence(_previous, hits))
                {
                    Uncertain = true;
                    _previous = hits.ToArray();
                }
            }
            else
            {
                if (overlap < hits.Count && !_running)
                {
                    Begin(now);
                }

                for (var i = overlap; i < hits.Count; i++)
                {
                    _meter.Add(new(now, hits[i].Kind, hits[i].Amount), now);
                    Hits++;
                    _lastHit = now;
                }

                // Retain the longer sequence through temporary OCR dropouts.
                if (overlap < hits.Count || hits.Count >= _previous.Length)
                {
                    _previous = hits.ToArray();
                }
            }
        }

        if (_running && leaving)
        {
            Finish(now);
        }
        else if (_running && inCombat != true && now - (_lastHit ?? _start) >= 5000)
        {
            Finish(_lastHit ?? now);
        }
    }

    private void Begin(long now)
    {
        _meter.Reset();
        _meter.Add(new(now, CombatKind.Enter, 0), now);
        _running = true;
        _start = now;
        _lastHit = null;
        Hits = 0;
        Uncertain = false;
    }

    private void Finish(long now)
    {
        _meter.Add(new(now, CombatKind.Exit, 0), now);
        _running = false;
    }

    private static bool IsSubsequence(Hit[] previous, List<Hit> current)
    {
        var index = 0;
        foreach (var hit in previous)
        {
            if (hit == current[index] && ++index == current.Count)
            {
                return true;
            }
        }

        return false;
    }

    // Find the latest common anchor. Gaps in the middle are common when chat fades or scrolls.
    private static int FindOverlap(Hit[] previous, List<Hit> current)
    {
        if (previous.Length == 0)
        {
            return 0;
        }

        for (var length = Math.Min(previous.Length, current.Count); length > 0; length--)
        {
            if (previous.AsSpan(previous.Length - length).SequenceEqual(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(current)[..length]))
            {
                return length;
            }
        }

        var last = current.LastIndexOf(previous[^1]);
        if (last >= 0)
        {
            return last + 1;
        }

        return -1;
    }

    private static Hit? TryParse(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || line.Length > 400)
        {
            return null;
        }

        var match = Outgoing().Match(line);
        if (!match.Success || match.Groups["target"].Value.Equals("yourself", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var number = match.Groups["amount"].Value.Replace(",", "", StringComparison.Ordinal)
            .Replace(" ", "", StringComparison.Ordinal);
        if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ||
            amount is <= 0 or > 999999)
        {
            return null;
        }

        return new Hit(amount, ConditionName().IsMatch(match.Groups["skill"].Value) ? CombatKind.Condition : CombatKind.Strike);
    }

    [GeneratedRegex(@"^\s*(?:\[?\d{1,2}:\d\d(?::\d\d)?\s*(?:AM|PM)?\]?\s*)?You\s+(?:(?:critically\s+)?hit|glance|steal life from)\s+(?<target>.+?)\s+for\s+(?<amount>\d{1,6}|\d{1,3}[, ]\s*\d{3})\s+(?:damage\s+)?using\s+(?<skill>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Outgoing();

    // A wrapped [Burning Speed] can end the first line at "[Burning". Only classify complete names.
    [GeneratedRegex(@"^(?:\[\s*(?:Bleeding|Burning|Poison|Poisoned|Torment|Confusion)\s*\]|Bleeding|Burning|Poison|Poisoned|Torment|Confusion)[.!]?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ConditionName();
}
