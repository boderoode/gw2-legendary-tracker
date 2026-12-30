using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

public sealed partial class PracticeLibrary
{
    // Morph IDs have no slot in v2/skills. Order comes from the build or the player's choices.
    public static IReadOnlyDictionary<int, string> MorphNames { get; } = new Dictionary<int, string>
    {
        [76798] = "Cleanse", [76959] = "Protect", [77163] = "Thorns",
        [76927] = "Demolish", [76806] = "Obliterate", [76815] = "Pierce", [77103] = "Shred"
    };

    public string[] ProfessionKeys { get; init; } = ["F1", "F2", "F3", "F4", "F5", "F6", "F7"];
    public Dictionary<string, int[]> MorphBars { get; init; } = [];
    public Dictionary<string, Dictionary<int, int>> ProfessionOverrides { get; init; } = [];

    private bool ValidProfessionData() =>
        ProfessionKeys is { Length: 7 } && ProfessionKeys.All(k => k != null) &&
        MorphBars != null && MorphBars.Values.All(b => b is { Length: 3 } && b.All(id => id == 0 || MorphNames.ContainsKey(id))) &&
        ProfessionOverrides != null && ProfessionOverrides.Values.All(m => m != null && m.Values.All(v => v is >= 1 and <= 7)) &&
        Plans.All(p => p?.Morphs is { Length: 0 or 3 });

    public int[] MorphOrder(PracticePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return MorphBars.GetValueOrDefault(plan.Guide ?? plan.Title) ?? plan.Morphs;
    }

    public int ProfessionSlot(PracticePlan plan, PracticeStep step)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(step);
        if (step.Id <= 0) return 0;
        if (MorphNames.ContainsKey(step.Id))
        {
            var index = Array.IndexOf(MorphOrder(plan), step.Id);
            return index < 0 ? 0 : index + 2;
        }
        if (ProfessionOverrides.TryGetValue(plan.Guide ?? plan.Title, out var map) && map.TryGetValue(step.Id, out var slot))
            return slot;
        if (step.Id == plan.HealToolbelt) return 1;
        // Antiquary artifacts have inconsistent slots in v2/skills. Offensive and defensive draws use separate keys.
        return step.Id switch
        {
            44364 or 68647 or 41380 => 1, // Justice and its stow action, including unlabelled casts
            76550 or 76582 or 76591 or 76633 or 76900 or 77192 or 77277 or 77288 => 2,
            76601 or 76674 or 76702 or 76733 or 76800 or 76816 or 76895 => 3,
            76642 or 76651 => 5,
            _ => step.Slot is { Length: 12 } && step.Slot.StartsWith("Profession_", StringComparison.Ordinal)
                && step.Slot[^1] is >= '1' and <= '7' ? step.Slot[^1] - '0' : 0
        };
    }

    public void AssignProfession(PracticePlan plan, int skill, int slot)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(skill);
        if (slot is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(slot));
        var key = plan.Guide ?? plan.Title;
        if (MorphNames.ContainsKey(skill))
        {
            if (slot is < 2 or > 4) throw new ArgumentOutOfRangeException(nameof(slot));
            var order = MorphOrder(plan);
            var next = order.Length == 3 ? order.ToArray() : new int[3];
            var prior = Array.IndexOf(next, skill);
            if (prior >= 0)
            {
                next[prior] = next[slot - 2];
                if (next[prior] > 0) ClearPersonalKey(plan, next[prior]);
            }
            next[slot - 2] = skill;
            MorphBars[key] = next;
        }
        else
        {
            if (!ProfessionOverrides.TryGetValue(key, out var map)) ProfessionOverrides[key] = map = [];
            if (slot == 0) map.Remove(skill);
            else map[skill] = slot;
        }
        ClearPersonalKey(plan, skill);
    }

    public void ResetProfession(PracticePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var key = plan.Guide ?? plan.Title;
        MorphBars.Remove(key);
        ProfessionOverrides.Remove(key);
    }

    private void ClearPersonalKey(PracticePlan plan, int skill)
    {
        plan.Bindings.Remove(skill);
        if (plan.Guide != null)
            foreach (var other in Plans.Where(p => p.Guide == plan.Guide)) other.Bindings.Remove(skill);
    }
}
