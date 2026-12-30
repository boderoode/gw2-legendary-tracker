using System.Globalization;
using System.Text.Json;

namespace Gw2LegendaryTracker.Core.Combat;

public sealed record Breakdown(string Name, double Value, string Amount, string Detail, string? Key = null)
{
    public double Ratio { get; init; }
}

public sealed record FightAnalysis(string Dps, string Damage, string Taken, string Review,
    IReadOnlyList<Breakdown> Skills, IReadOnlyList<Breakdown> Boons, IReadOnlyList<Breakdown> Incoming,
    IReadOnlyList<Breakdown> Opportunities, IReadOnlyList<Breakdown> Mechanics);

internal static class ReportFields
{
    internal static JsonElement Field(this JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) ? value : default;

    internal static JsonElement At(this JsonElement items, int i) =>
        items.ValueKind == JsonValueKind.Array && i >= 0 && i < items.GetArrayLength() ? items[i] : default;

    internal static IEnumerable<JsonElement> Items(this JsonElement items) =>
        items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : [];

    internal static string Label(this JsonElement item, string key) =>
        item.Field(key).ValueKind == JsonValueKind.String ? item.Field(key).GetString() ?? "" : "";

    internal static double? Number(this JsonElement item, string key)
    {
        var field = item.Field(key);
        return field.ValueKind == JsonValueKind.Number && field.TryGetDouble(out var value) && double.IsFinite(value) ? value : null;
    }
}

/// <summary>Reads Elite Insights raw JSON. Array indices refer to the unmodified player, target and phase lists.</summary>
public sealed partial class FightReport
{
    private readonly JsonElement _root;
    private static readonly Dictionary<int, string> BoonNames = new()
    {
        [740]="Might", [725]="Fury", [1187]="Quickness", [30328]="Alacrity", [1122]="Stability",
        [743]="Aegis", [717]="Protection", [718]="Regeneration", [726]="Vigor", [719]="Swiftness",
        [26980]="Resistance", [873]="Resolution",
    };

    public FightReport(JsonElement root)
    {
        _root = root;
        Name = root.Label("fightName");
        Players = root.Field("players").Items().Select(p => $"{p.Label("name")}  ·  {p.Label("profession")}").ToArray();
        Phases = root.Field("phases").Items().Select(p => p.Label("name")).ToArray();
        Targets = root.Field("targets").Items().Select(p => p.Label("name")).Prepend("All targets").ToArray();
        if (Name.Length == 0 || Players.Count == 0 || Phases.Count == 0 || root.Field("players").At(0).Field("dpsAll").At(0).ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Expected an Elite Insights raw JSON combat report.");
        }

        Recorder = Math.Max(0, root.Field("players").Items().ToList().FindIndex(p => p.Label("name") == root.Label("recordedBy")));
    }

    public string Name { get; }
    public double? EncounterId => _root.Number("triggerID");
    public bool LegendaryChallenge => _root.Field("isLegendaryCM").ValueKind == JsonValueKind.True;
    public string CharacterName(int player) => _root.Field("players").At(player).Label("name");
    public bool? ChallengeMode => _root.Field("isCM").ValueKind switch
    {
        JsonValueKind.True => true, JsonValueKind.False => false, _ => null
    };
    public string Date => _root.Label("timeStartStd") is { Length: > 0 } date ? date : _root.Label("timeStart");
    public bool IsBridge => _root.Field("bridgeSource").ValueKind == JsonValueKind.True;
    public bool IsSummary => _root.Label("summarySource").Length > 0;
    public bool IsEvtc => _root.Label("evtcSource").Length > 0;
    public string Source => IsBridge ? "ArcDPS bridge · Your combat window" : IsSummary ? _root.Label("summarySource") : IsEvtc ? "EVTC · Player hits only" : "Elite Insights";
    public (double? Dps, double? Damage, double? Taken, JsonElement Timeline, JsonElement Rotation) Measurements(int player, int phase, int target)
    {
        var actor = _root.Field("players").At(player);
        var stats = target == 0 ? actor.Field("dpsAll").At(phase) : actor.Field("dpsTargets").At(target - 1).At(phase);
        var series = target == 0 ? actor.Field("damage1S").At(phase) : actor.Field("targetDamage1S").At(target - 1).At(phase);
        return (stats.Number("dps"), stats.Number("damage"), actor.Field("defenses").At(phase).Number("damageTaken"), series, actor.Field("rotation"));
    }
    public string Outcome => IsBridge || IsSummary ? "Saved" : _root.Field("success").ValueKind switch
    {
        JsonValueKind.True => "Clear", JsonValueKind.False => "Attempt", _ => "Unknown",
    };
    public int Recorder { get; }
    public IReadOnlyList<string> Players { get; }
    public IReadOnlyList<string> Phases { get; }
    public IReadOnlyList<string> Targets { get; }

    private static string N(double? value) => value?.ToString("N0", CultureInfo.InvariantCulture) ?? "—";
    private static string Clock(double seconds) => $"{(int)(seconds / 60):00}:{(int)(seconds % 60):00}";

    public FightAnalysis Analyze(int playerIndex, int phaseIndex, int targetIndex)
    {
        var player = _root.Field("players").At(playerIndex);
        var phase = _root.Field("phases").At(phaseIndex);
        var start = phase.Number("start") ?? 0;
        var end = phase.Number("end") ?? _root.Number("durationMS") ?? 0;
        var seconds = (end - start) / 1000;
        JsonElement Select(string all, string byTarget) => (targetIndex == 0
            ? player.Field(all) : player.Field(byTarget).At(targetIndex - 1)).At(phaseIndex);
        var stats = Select("dpsAll", "dpsTargets");
        var damage = stats.Number("damage");
        var taken = player.Field("defenses").At(phaseIndex).Number("damageTaken");
        var outgoing = Select("totalDamageDist", "targetDamageDist");
        var incoming = player.Field("totalDamageTaken").At(phaseIndex);
        var review = new List<Breakdown>();
        var casts = player.Field("rotation").Items()
            .SelectMany(group => group.Field("skills").Items()
                .Where(skill => skill.Number("castTime") is { } time && time >= start && time < end)
                .Select(skill => (Id: "s" + NId(group.Number("id")), Time: skill.Number("castTime")!.Value)))
            .OrderBy(x => x.Time).ToLookup(x => x.Id);

        List<Breakdown> Distribution(JsonElement entries, double? total, bool received)
        {
            var result = new List<Breakdown>();
            foreach (var skill in entries.Items())
            {
                var indirect = skill.Field("indirectDamage").ValueKind == JsonValueKind.True;
                var key = (indirect ? "b" : "s") + NId(skill.Number("id"));
                var name = _root.Field(indirect ? "buffMap" : "skillMap").Field(key).Label("name");
                if (name.Length == 0) name = key;
                var amount = skill.Number("totalDamage") ?? 0;
                var connected = skill.Number("connectedHits");
                var crit = skill.Number("crit");
                var lost = (skill.Number("missed") ?? 0) + (skill.Number("evaded") ?? 0) +
                           (skill.Number("invulned") ?? 0) + (skill.Number("blocked") ?? 0);
                var failures = $"Blind misses  {N(skill.Number("missed"))}    ·    Evaded  {N(skill.Number("evaded"))}\nBlocked  {N(skill.Number("blocked"))}    ·    Absorbed / invulnerable  {N(skill.Number("invulned"))}";
                if (!received && !indirect && lost > 0)
                {
                    review.Add(new(name, lost, lost == 1 ? "1 failed hit" : $"{N(lost)} failed hits", failures + "\n\nCheck target timing before spending a burst skill. These outcomes do not establish how much damage was recoverable."));
                }

                if (amount <= 0) continue;
                var share = total > 0 ? $"  ·  {amount / total.Value:P1}" : "";
                var detail = $"{(indirect ? "Indirect" : "Direct")}   ·   {key}\n\nDamage   {N(amount)}{share}\nPer second   {N(seconds > 0 ? amount / seconds : null)}\nHits   {N(skill.Number("hits"))}    ·    Connected   {N(connected)}\nAverage per connection   {N(connected > 0 ? amount / connected : null)}\nMin   {N(skill.Number("min"))}    ·    Max   {N(skill.Number("max"))}\nCritical hits   {N(crit)}    ·    Crit damage   {N(skill.Number("critDamage"))}\n\n{failures}";
                if (!received && !indirect && casts.Contains(key))
                {
                    var times = casts[key].Select(x => Clock(x.Time / 1000)).ToArray();
                    detail += $"\n\nRecorded casts   {times.Length}   ·   All targets\n" + string.Join("   ·   ", times);
                }

                if (!indirect && crit == 0 && connected > 0) detail += "\n\nCrit rate   0%";
                if (!indirect && crit > 0 && connected >= crit && skill.Number("critDamage") is { } critical)
                {
                    detail += $"\n\nCrit rate   {crit / connected:P1}\nAverage critical hit   {N(critical / crit)}";
                    if (connected > crit)
                        detail += $"\nAverage non-critical hit   {N((amount - critical) / (connected - crit))}";
                }

                if (IsSummary) detail = $"Recorded damage   {N(amount)}{share}\n\nOnly totals were captured. Import a full report for skills, boons and mechanics.";
                result.Add(new(name, amount, N(amount) + share, detail, key));
            }

            return Bars(result);
        }

        var skills = Distribution(outgoing, damage, false);
        var received = Distribution(incoming, taken, true);
        var boons = new List<Breakdown>();
        var missingIntervals = new List<(string Name, double Start, double End)>();
        foreach (var buff in player.Field("buffUptimes").Items())
        {
            var id = (int)(buff.Number("id") ?? 0);
            if (!BoonNames.TryGetValue(id, out var name)) continue;
            var data = buff.Field("buffData").At(phaseIndex);
            var stacks = id is 740 or 1122;
            var percent = data.Number(stacks ? "presence" : "uptime");
            if (percent is null or < 0 or > 100) continue;
            var extra = stacks && data.Number("uptime") is { } average ? $"\nAverage stacks   {average:0.0}" : "";
            var gaps = new List<string>();
            double? absent = null;
            void EndAbsence(double until)
            {
                if (absent is not { } since || until <= since) return;
                missingIntervals.Add((name, since, until));
                if (until - since >= 1000) gaps.Add($"{Clock(since / 1000)} – {Clock(until / 1000)}");
            }

            foreach (var state in buff.Field("states").Items())
            {
                if (state.At(0).ValueKind != JsonValueKind.Number || state.At(1).ValueKind != JsonValueKind.Number) continue;
                var time = state.At(0).GetDouble();
                if (time > end) break;
                if (state.At(1).GetDouble() <= 0) absent ??= Math.Max(start, time);
                else
                {
                    EndAbsence(time);
                    absent = null;
                }
            }
            EndAbsence(end);
            if (gaps.Count > 0) extra += "\n\nGaps ≥ 1 s   ·   Fight clock\n" + string.Join("\n", gaps);
            var missing = seconds * (1 - percent.Value / 100);
            boons.Add(new(name, percent.Value, $"{percent:0.0}%", $"Received during the selected phase\n\nPresent   {percent:0.0}%{extra}\nWithout boon   ~{missing:0.0} s\n\nCheck positioning and subgroup coverage. Downtime may include transitions.") { Ratio = percent.Value / 100 });
        }

        var events = _root.Field("mechanics").Items().SelectMany(m => m.Field("mechanicsData").Items()
            .Where(item => item.Label("actor") == player.Label("name"))
            .Select(item => (Time: item.Number("time"), Name: m.Label("name"))))
            .Where(item => item.Time >= start && item.Time <= end).OrderBy(item => item.Time).ToArray();
        var receivedSeries = player.Field("damageTaken1S").At(phaseIndex).Items()
            .Select(item => item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out var amount) ? (long?)amount : null)
            .ToArray();

        string Context(int first, int last)
        {
            var from = start + first * 1000;
            var until = Math.Min(end, start + last * 1000);
            var lines = new List<string>();
            if (last < receivedSeries.Length && receivedSeries[first] is long before &&
                receivedSeries[last] is long after && after >= before)
                lines.Add($"Damage taken   {N(after - before)}");
            foreach (var item in events.Where(x => x.Time >= from && x.Time < until).Take(8))
                lines.Add($"{Clock(item.Time!.Value / 1000)}   {item.Name}");
            var overlaps = missingIntervals.Where(x => x.Start < until && x.End > from)
                .GroupBy(x => x.Name).Select(group => (group.Key,
                    Seconds: group.Sum(x => Math.Min(until, x.End) - Math.Max(from, x.Start)) / 1000))
                .Where(x => x.Seconds >= 0.1).OrderByDescending(x => x.Seconds);
            foreach (var overlap in overlaps)
                lines.Add($"Without {overlap.Key}   {overlap.Seconds:0.0} s");
            return lines.Count == 0 ? "" : "\n\nSame interval · Fight clock\n" + string.Join("\n", lines) +
                "\n\nOverlap alone does not establish a cause.";
        }

        var series = Select("damage1S", "targetDamage1S").Items().ToArray();
        var run = 0;
        for (var i = 1; i < series.Length; i++)
        {
            if (series[i].ValueKind == JsonValueKind.Number && series[i-1].ValueKind == JsonValueKind.Number &&
                series[i].TryGetInt64(out var a) && series[i-1].TryGetInt64(out var b) && a == b && i <= seconds)
            {
                run++;
            }
            else
            {
                Gap(i - 1);
            }
        }

        Gap(series.Length - 1);
        void Gap(int stop)
        {
            if (run >= 3)
            {
                var offset = start / 1000;
                review.Add(new($"No damage  ·  {Clock(offset + stop - run)} – {Clock(offset + stop)}", run, $"{run} s",
                    "No damage recorded for this target selection. Check movement, downtime, revives or invulnerability before changing your rotation." + Context(stop - run, stop), "interval"));
            }
            run = 0;
        }

        long peak = 0;
        var peakEnd = 0;
        for (var i = 1; i < receivedSeries.Length && i <= seconds; i++)
        {
            if (receivedSeries[i - 1] is not long before || receivedSeries[i] is not long after || after - before <= peak) continue;
            peakEnd = i;
            peak = after - before;
        }
        if (peak > 0)
        {
            review.Add(new($"Incoming spike  ·  {Clock(start / 1000 + peakEnd - 1)}", peak, N(peak),
                "Highest damage received in a full one-second bucket. Check the mechanic and defensive options before marking damage avoidable." +
                Context(peakEnd - 1, peakEnd), "interval"));
        }

        var mechanics = new List<Breakdown>();
        foreach (var mechanic in _root.Field("mechanics").Items())
        {
            var times = mechanic.Field("mechanicsData").Items().Where(x => x.Label("actor") == player.Label("name"))
                .Select(x => x.Number("time")).OfType<double>().Where(t => t >= start && t <= end).ToArray();
            if (times.Length == 0) continue;
            mechanics.Add(new(mechanic.Label("name"), times.Length, times.Length == 1 ? "1 event" : $"{times.Length} events",
                mechanic.Label("description") + "\n\nFight clock\n" + string.Join("   ·   ", times.Select(t => Clock(t / 1000))) +
                "\n\nA mechanic can be an assignment or a success. Check the encounter before calling it a mistake."));
        }

        return new(N(stats.Number("dps")), N(damage), N(taken), seconds > 0 ? Clock(seconds) : "—",
            skills, boons.OrderByDescending(x => x.Value).ToList(), received, review, Bars(mechanics));
    }

    private static string NId(double? id) => id?.ToString("0", CultureInfo.InvariantCulture) ?? "?";

    private static List<Breakdown> Bars(List<Breakdown> rows)
    {
        var max = rows.Count == 0 ? 1 : rows.Max(r => r.Value);
        return rows.OrderByDescending(r => r.Value).Select(r => r with { Ratio = r.Value / max }).ToList();
    }
}
