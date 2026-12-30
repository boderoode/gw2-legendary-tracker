namespace Gw2LegendaryTracker.Core.Combat;

public sealed record WeaponLoadout(WeaponBar First, WeaponBar? Second = null)
{
    public string Label => Second == null ? First.Label : $"{First.Label}  ·  {Second.Label}";

    public static WeaponLoadout? FromSlots(string? mainA, string? offA, string? mainB, string? offB)
    {
        static WeaponBar? Pair(string? main, string? off, string? sharedMain, string? sharedOff)
        {
            if (main == null && off == null) return null;
            if (main != null && WeaponBar.WholeBar(main)) return new(main, main);
            if (main == null && sharedMain != null && !WeaponBar.WholeBar(sharedMain)) main = sharedMain;
            return new(main, off ?? sharedOff);
        }
        var a = Pair(mainA, offA, mainB, offB);
        var b = Pair(mainB, offB, mainA, offA);
        if (a == null) return b == null ? null : new(b);
        return new(a, a == b ? null : b);
    }

    public bool Includes(WeaponBar bar) => First == bar || Second == bar;

    // Bit mask of sets which can execute this step. A kit or tome temporarily replaces either set.
    private int Compatible(PracticeStep step, string? profession)
    {
        if (step.Slot == "Swap") return 0;
        if (profession != null && WeaponIndex.Lookup(step.Id) is { } skill && skill.Profession != profession) return 0;
        var target = WeaponIndex.ForSkill(step.Id);
        if (target == null) return step.Slot.StartsWith("Weapon_", StringComparison.Ordinal) ? 0 : 3;
        if (target.Value.Weapon == WeaponBar.Justice || WeaponBar.Kit(target.Value.Weapon)) return 3;
        return (First.Requirement(step) == null ? 1 : 0) |
            (Second != null && Second.Requirement(step) == null ? 2 : 0);
    }

    public WeaponSequence Filter(IReadOnlyList<PracticeStep> steps, string? profession = null)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var output = new List<PracticeStep>();
        var indices = new List<int>();
        var elapsed = 0;
        var possible = 3;
        var pendingSwap = -1;
        var include = new bool[steps.Count];
        void Keep(int i)
        {
            var step = steps[i];
            if (indices.Count > 0) elapsed += Math.Max(0, step.TimeMs - steps[i - 1].TimeMs);
            indices.Add(i);
            output.Add(step with { TimeMs = elapsed });
        }
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.Slot == "Swap") { pendingSwap = i; continue; }
            var sets = Compatible(step, profession);
            if (sets == 0) continue;
            if ((possible & sets) == 0)
            {
                if (pendingSwap >= 0) include[pendingSwap] = true;
                possible = sets;
            }
            else possible &= sets;
            if (sets != 3) pendingSwap = -1;
            include[i] = true;
        }
        for (var i = 0; i < steps.Count; i++)
            if (include[i]) Keep(i);
        return new(output.ToArray(), indices.ToArray());
    }
}

public sealed record WeaponSequence(PracticeStep[] Steps, int[] SourceIndices);
