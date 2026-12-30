using System.Globalization;

namespace Gw2LegendaryTracker.Core.Combat;

public sealed record WeaponMatch(string Weapon, int Slot, int Skill, double Score, double Margin)
{
    public bool Reliable => Score >= .72 && Margin >= .09;
}

public sealed record WeaponBar(string? Main, string? Off)
{
    public const string Justice = "Tome of Justice";
    public static WeaponBar Unknown { get; } = new(null, null);
    public string Label => Main == Off ? Main ?? "Reading weapons…" : $"{Main ?? "?"} / {Off ?? "?"}";

    public WeaponBar ConfirmWith(WeaponBar previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        return new(Main == previous.Main ? Main : null, Off == previous.Off ? Off : null);
    }

    public static bool Kit(string? type) => type is "Med Kit" or "Bomb Kit" or "Grenade Kit" or "Tool Kit"
        or "Elite Mortar Kit" or "Elixir Gun" or "Flamethrower";

    internal static bool WholeBar(string type) => Kit(type) || type is "Greatsword" or "Hammer" or "Longbow" or
        "Shortbow" or "Rifle" or "Spear" or "Speargun" or "Staff" or "Trident" or Justice;

    public static WeaponBar Resolve(IEnumerable<WeaponMatch> matches, WeaponLoadout? equipped = null)
    {
        ArgumentNullException.ThrowIfNull(matches);
        var votes = matches.Where(m => m.Reliable).DistinctBy(m => m.Slot).ToArray();
        var whole = votes.Where(m => WholeBar(m.Weapon)).GroupBy(m => m.Weapon).OrderByDescending(g => g.Count()).FirstOrDefault();
        if (whole != null && whole.Count() >= 2 && whole.Count() * 2 > votes.Length)
            return new(whole.Key, whole.Key);
        // A reliable partial observation may uniquely identify an equipped pair.
        // No votes or a common main hand cannot distinguish two sets.
        if (equipped != null && votes.Length > 0)
        {
            bool Fits(WeaponBar set) => votes.All(v =>
                (v.Slot <= 3 ? set.Main : set.Off) == v.Weapon &&
                (WeaponIndex.RequiredOffhand(v.Skill) is not string off || off == (set.Off ?? "Nothing")));
            var a = Fits(equipped.First);
            var b = equipped.Second != null && Fits(equipped.Second);
            if (a != b) return a ? equipped.First : equipped.Second!;
        }
        string? Hand(bool off)
        {
            var group = votes.Where(m => (m.Slot > 3) == off).ToArray();
            if (group.Length == 0 || group.Any(m => WholeBar(m.Weapon))) return null;
            var best = group.GroupBy(m => m.Weapon).MaxBy(g => g.Count())!;
            return best.Count() * 2 > group.Length && (best.Count() >= 2 || best.First() is { Score: >= .87, Margin: >= .18 })
                ? best.Key : null;
        }
        return new(Hand(false), Hand(true));
    }

    public bool Completes(WeaponBar previous, PracticeStep step)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(step);
        if (Main == null || Off == null || previous.Main == null || previous.Off == null || previous == this) return false;
        if (step.Id is 44364 or 68647) return Main == Justice;
        if (step.Id == 41380) return previous.Main == Justice && Main != Justice;
        if (Kit(Main)) return step.Name == Main;
        return step.Slot == "Swap" && Main != Justice && previous.Main != Justice && !Kit(previous.Main);
    }

    public PracticeStep? TomeAction(PracticeStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (Main == null || Off == null || WeaponIndex.Lookup(step.Id) is not { } target) return null;
        if (target.Weapon == Justice && Main != Justice)
            return new(44364, "Open Tome of Justice", 0, "Profession_1");
        if (target.Weapon != Justice && Main == Justice)
            return new(41380, "Stow tome", 0, "Profession_1");
        return null;
    }

    public string? Requirement(PracticeStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        var target = WeaponIndex.ForSkill(step.Id);
        if (target == null) return step.Slot.StartsWith("Weapon_", StringComparison.Ordinal) ? "Unverified skill" : null;
        var active = target.Value.Slot > 3 ? Off : Main;
        if (active == target.Value.Weapon)
        {
            var other = WeaponIndex.RequiredOffhand(step.Id);
            if (other == "Nothing") return Off == null ? null : "Requires empty offhand";
            return other == null || Off == other ? null : Off == null ? $"Check offhand {other}" : $"Switch offhand to {other}";
        }
        if (active == null) return $"Check {target.Value.Weapon}";
        if (target.Value.Weapon == Justice) return "Open Tome of Justice";
        if (active == Justice) return "Stow tome";
        if (Kit(target.Value.Weapon)) return $"Equip {target.Value.Weapon}";
        if (Kit(active)) return $"Stow {active}";
        return $"Switch to {target.Value.Weapon}";
    }
}

public sealed record WeaponSkill(int Id, string Name, string Profession, string Weapon, int Slot, string? Off);

public static class WeaponIndex
{
    public static bool IsWeapon(string type) => type != WeaponBar.Justice && !WeaponBar.Kit(type) &&
        Entries.Any(e => e.Weapon == type);
    private sealed record Entry(string Profession, string Weapon, int Slot, int Id, byte[] Pattern, string? Off, string Name);
    public static string? RequiredOffhand(int skill) => Lookup(skill)?.Off;
    private static readonly Entry[] Entries = Load();
    private static readonly Dictionary<(string, int), Entry[]> Candidates =
        Entries.GroupBy(e => (e.Profession, e.Slot)).ToDictionary(g => g.Key, g => g.ToArray());

    private static Entry[] Load()
    {
        using var stream = typeof(WeaponIndex).Assembly.GetManifestResourceStream("WeaponIndex.tsv")!;
        using var reader = new StreamReader(stream);
        var rows = new List<Entry>();
        while (reader.ReadLine() is { } line)
        {
            var row = line.Split('\t');
            rows.Add(new(row[0], row[1], int.Parse(row[2], CultureInfo.InvariantCulture),
                int.Parse(row[3], CultureInfo.InvariantCulture), Convert.FromBase64String(row[4]), row[5] == "-" ? null : row[5], row[6]));
        }
        return rows.ToArray();
    }

    private static readonly Dictionary<int, WeaponSkill> Skills = BuildCatalog();

    private static Dictionary<int, WeaponSkill> BuildCatalog()
    {
        var catalog = Entries.ToDictionary(e => e.Id,
            e => new WeaponSkill(e.Id, e.Name, e.Profession, e.Weapon, e.Slot, e.Off));
        // The release of pistol 5 has no separate icon in the API.
        catalog.TryAdd(71818, catalog[71817] with { Id = 71818, Name = "Fire Jurisdiction" });
        return catalog;
    }

    public static WeaponSkill? Lookup(int skill) => Skills.GetValueOrDefault(skill);

    public static IEnumerable<WeaponSkill> ForBar(string profession, WeaponBar bar)
    {
        ArgumentNullException.ThrowIfNull(bar);
        return Skills.Values.Where(s => s.Profession == profession &&
            s.Weapon == (s.Slot <= 3 ? bar.Main : bar.Off) && (s.Off == null || s.Off == (bar.Off ?? "Nothing")))
            .OrderBy(s => s.Slot).ThenBy(s => s.Id);
    }

    public static (string Weapon, int Slot)? ForSkill(int skill)
    {
        return Lookup(skill) is { } item ? (item.Weapon, item.Slot) : null;
    }

    // Compare spatial patterns, allowing brightness changes from cooldown shading.
    // Ignore the outer frame and binding label. Never retain the observed pixels.
    public static WeaponMatch? Identify(string profession, int slot, ReadOnlySpan<byte> bgra, int size, bool timer)
    {
        if (size is < 24 or > 160 || bgra.Length != size * size * 4 ||
            !Candidates.TryGetValue((profession, slot), out var candidates)) return null;
        Span<int> bins = stackalloc int[192];
        Span<int> count = stackalloc int[64];
        bins.Clear();
        count.Clear();
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var bin = y * 8 / size * 8 + x * 8 / size;
            count[bin]++;
            for (var c = 0; c < 3; c++) bins[bin*3+c] += bgra[(y*size+x)*4+c];
        }
        for (var i = 0; i < bins.Length; i++) bins[i] /= count[i/3];
        Entry? best = null;
        double top = 0, second = 0;
        foreach (var candidate in candidates)
        {
            var score = Compare(bins, candidate.Pattern, timer);
            if (score > top)
            {
                if (best?.Weapon != candidate.Weapon) second = top;
                top = score;
                best = candidate;
            }
            else if (candidate.Weapon != best?.Weapon) second = Math.Max(score, second);
        }
        return best == null ? null : new(best.Weapon, slot, best.Id, top, top - second);
    }

    private static double Compare(ReadOnlySpan<int> sample, byte[] pattern, bool timer)
    {
        double a = 0, b = 0, aa = 0, bb = 0, ab = 0;
        var n = 0;
        for (var y = 1; y <= 6; y++)
        for (var x = 1; x <= 6; x++)
        {
            if (y == 6 && x is >= 2 and <= 5 || timer && y is >= 2 and <= 5 && x is >= 2 and <= 5) continue;
            for (var c = 0; c < 3; c++)
            {
                var j = (y*8+x)*3+c;
                var u = sample[j];
                var v = pattern[j];
                a += u; b += v; aa += u*u; bb += v*v; ab += u*v; n++;
            }
        }
        var variance = aa - a*a/n;
        var reference = bb - b*b/n;
        return variance < 64*n || reference < 64*n ? 0 : (ab-a*b/n)/Math.Sqrt(variance*reference);
    }
}
