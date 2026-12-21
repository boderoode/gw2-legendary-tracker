using System.Globalization;

namespace Gw2LegendaryTracker.Core.Combat;

/// <summary>Observed HUD values only. Absence of a numeral never means the skill is ready.</summary>
public sealed class HudCooldowns
{
    private sealed record Reading(decimal Value, long FirstSeen, long LastSeen, bool Confirmed);
    private readonly Dictionary<string, Reading> _samples = [];
    public const int LifetimeMs = 850;

    public void Clear() => _samples.Clear();

    public void Observe(string slot, string? text, long now)
    {
        if (!TrySeconds(text, out var seconds))
        {
            _samples.Remove(slot);
            return;
        }

        var prior = _samples.GetValueOrDefault(slot);
        var consistent = prior != null && now - prior.LastSeen is > 0 and <= LifetimeMs &&
            prior.Value - seconds is >= 0 and <= 2;
        var start = consistent && prior!.Value == seconds ? prior.FirstSeen : now;
        _samples[slot] = new(seconds, start, now, consistent);
    }

    public decimal? Get(string slot, long now) =>
        _samples.TryGetValue(slot, out var reading) && reading.Confirmed &&
        now - reading.LastSeen is >= 0 and <= LifetimeMs && now - reading.FirstSeen <= 1800
            ? reading.Value : null;

    public static bool TrySeconds(string? text, out decimal value)
    {
        value = 0;
        var number = text?.Trim().Replace(',', '.');
        if (number is not { Length: > 0 and <= 4 }) return false;
        int dot = number.IndexOf('.');
        if (dot >= 0 && (dot != 1 || number.Length != 3)) return false;
        if (dot == -1 && number.Length > 1 && number[0] == '0') return false;
        return decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
            && value is > 0 and <= 300;
    }
}
