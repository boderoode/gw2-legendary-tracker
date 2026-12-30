using System.Globalization;
using System.Text.Json;

namespace Gw2LegendaryTracker.Core.Combat;

public sealed partial class FightReport
{
    private sealed record Cast(double Time, int Id, string Name);

    public double? GameBuild => _root.Number("gW2Build") ?? _root.Number("gw2Build");

    private double Duration(int phase)
    {
        var p = _root.Field("phases").At(phase);
        return (p.Number("end") ?? 0) - (p.Number("start") ?? 0);
    }

    private Cast[] Opening(int player, int phase, double window)
    {
        var start = _root.Field("phases").At(phase).Number("start") ?? 0;
        var list = new List<Cast>();
        foreach (var group in _root.Field("players").At(player).Field("rotation").Items())
        {
            if (group.Number("id") is not double key || key <= 0 || key > int.MaxValue) continue;
            var id = (int)key;
            var name = _root.Field("skillMap").Field("s" + id.ToString(CultureInfo.InvariantCulture)).Label("name");
            foreach (var skill in group.Field("skills").Items())
            {
                if (skill.Number("castTime") is not double time || time < start || time >= start + window) continue;
                list.Add(new(time - start, id, name.Length > 0 ? name : $"Skill #{id}"));
            }
        }
        return list.OrderBy(c => c.Time).ToArray();
    }

    private static double? OpeningDps(JsonElement timeline, int seconds)
    {
        var start = timeline.At(0);
        var end = timeline.At(seconds);
        if (start.ValueKind != JsonValueKind.Number || end.ValueKind != JsonValueKind.Number ||
            !start.TryGetInt64(out var first) || !end.TryGetInt64(out var last) || last < first || first < 0) return null;
        return (last - first) / (double)seconds;
    }

    private static IEnumerable<Breakdown> SkillDifferences(FightAnalysis current, FightAnalysis baseline,
        double currentSeconds, double referenceSeconds)
    {
        if (currentSeconds <= 0 || referenceSeconds <= 0) yield break;
        // A missing distribution row cannot establish that the skill was never used.
        var left = current.Skills.Where(row => row.Key is not (null or "s?" or "b?")).ToLookup(row => row.Key);
        var right = baseline.Skills.ToLookup(row => row.Key);
        var changes = left.Where(g => g.Count() == 1 && right[g.Key].Count() == 1)
            .Select(g => (Skill: g.First(), Selected: g.First().Value / currentSeconds,
                Reference: right[g.Key].First().Value / referenceSeconds))
            .Where(s => Math.Abs(s.Selected - s.Reference) >= 1)
            .OrderByDescending(s => Math.Abs(s.Selected - s.Reference)).Take(5);
        foreach (var item in changes)
        {
            var delta = item.Selected - item.Reference;
            var hint = item.Skill.Key!.StartsWith('b')
                ? "Check condition application and target uptime. Ticks are not casts."
                : "Compare hit count, critical hits and opening casts before changing your rotation.";
            yield return new(item.Skill.Name, delta, $"{delta:+#,0;-#,0;0} DPS",
                $"Damage per second · {item.Skill.Key} · All targets\nSelected   {N(item.Selected)}\nReference   {N(item.Reference)}\n\n{hint}\n\nThis compares the same skill ID across both phases. Differences can include encounter downtime and gear.",
                "difference-" + item.Skill.Key);
        }
    }

    public IReadOnlyList<Breakdown> Compare(int player, int phase, FightReport reference, int other, int otherPhase)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var rows = new List<Breakdown>();
        var current = Analyze(player, phase, 0);
        var baseline = reference.Analyze(other, otherPhase, 0);
        var selected = Measurements(player, phase, 0);
        var benchmark = reference.Measurements(other, otherPhase, 0);
        var rate = selected.Dps;
        var goal = benchmark.Dps;
        var window = Math.Min(30000, Math.Min(Duration(phase), reference.Duration(otherPhase)));
        var notes = new List<string>();
        var profession = _root.Field("players").At(player).Label("profession");
        var otherProfession = reference._root.Field("players").At(other).Label("profession");
        if (IsBridge || reference.IsBridge || IsSummary || reference.IsSummary)
            notes.Add("Overlay timing uses your combat window. Check that the selected fights cover the same activity.");
        else
        {
            if (Name != reference.Name) notes.Add("Different encounters");
            if (Phases[phase] != reference.Phases[otherPhase]) notes.Add("Different phase labels");
            if (profession.Length > 0 && otherProfession.Length > 0 && profession != otherProfession)
                notes.Add($"Different professions or specializations · {profession} / {otherProfession}");
        }
        if (GameBuild is double build && reference.GameBuild is double otherBuild && build != otherBuild)
            notes.Add("Different game builds");
        var warning = notes.Count > 0 ? string.Join("\n", notes) + "\n\n" : "";
        var context = warning + $"Selected   {Name} · {Phases[phase]} · {Duration(phase)/1000:0.0}s\n" +
            $"Reference   {reference.Name} · {reference.Phases[otherPhase]} · {reference.Duration(otherPhase)/1000:0.0}s\n" +
            $"Game builds   {N(GameBuild)} / {N(reference.GameBuild)}\n\n" +
            "Check targets, build, boons and encounter downtime. This difference is not a measure of recoverable damage.";
        if (goal > 0 && rate >= 0)
            rows.Add(new("All-target DPS", rate.Value, $"{rate / goal:P1} of reference",
                $"Selected   {current.Dps}\nReference   {baseline.Dps}\nDifference   {rate - goal:+#,0;-#,0;0}\n\n{context}")
                { Ratio = Math.Min(1, rate.Value / goal.Value) });

        var checkpoints = new List<string>();
        foreach (var seconds in new[] { 5, 10, 20, 30 })
        {
            if (seconds * 1000 > window) break;
            var one = OpeningDps(selected.Timeline, seconds);
            var two = OpeningDps(benchmark.Timeline, seconds);
            if (one.HasValue && two.HasValue)
                checkpoints.Add($"{seconds}s   {N(one)} / {N(two)} DPS   ({one - two:+#,0;-#,0;0})");
        }
        if (checkpoints.Count > 0)
            rows.Add(new("Opening DPS", 0, "Selected / reference",
                "Average DPS from phase start\n\n" + string.Join("\n", checkpoints) +
                "\n\nCompare burst timing with the opening sequence.\n\n" + context, "opening-dps"));

        if (!IsSummary && !reference.IsSummary)
            rows.AddRange(SkillDifferences(current, baseline, Duration(phase) / 1000, reference.Duration(otherPhase) / 1000));

        foreach (var boon in current.Boons)
        {
            var match = baseline.Boons.FirstOrDefault(b => b.Name == boon.Name);
            if (match == null) continue;
            var delta = boon.Value - match.Value;
            rows.Add(new(boon.Name, delta, $"{delta:+0.0;-0.0;0} pp",
                $"Coverage difference in percentage points\nSelected   {boon.Amount}\nReference   {match.Amount}\n\n{boon.Detail}"));
        }

        var a = Opening(player, phase, window);
        var b = reference.Opening(other, otherPhase, window);
        if (a.Length == 0 && b.Length == 0) return rows;
        static string Sequence(Cast[] list) => list.Length == 0 ? "No casts reported" :
            string.Join("\n", list.Take(40).Select(c => $"{c.Time / 1000:0.00}s   {c.Name}"));
        rows.Add(new("Opening sequence", 0, $"First {window/1000:0.##} s",
            $"Up to 40 reported casts per side, starting at phase start. Precasts are excluded.\n\nSelected\n{Sequence(a)}\n\nReference\n{Sequence(b)}"));
        if (a.Length == 0 || b.Length == 0) return rows;
        var left = a.ToLookup(c => c.Id);
        var right = b.ToLookup(c => c.Id);
        static string Times(IEnumerable<Cast> items) => string.Join(", ", items.Take(40).Select(c => $"{c.Time/1000:0.00}s"));
        foreach (var cast in b.Concat(a).DistinctBy(c => c.Id))
        {
            var x = left[cast.Id];
            var y = right[cast.Id];
            rows.Add(new(cast.Name, x.Count(), $"{x.Count()} / {y.Count()} casts",
                $"First {window/1000:0.##} s · Skill #{cast.Id}\n\nSelected   {x.Count()}\n{Times(x)}\n\nReference   {y.Count()}\n{Times(y)}\n\nA difference can reflect skill variants or encounter mechanics."));
        }
        return rows;
    }
}
