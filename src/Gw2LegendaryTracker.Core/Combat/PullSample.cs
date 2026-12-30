namespace Gw2LegendaryTracker.Core.Combat;

public sealed record PullSample(string Date, string Outcome, string Length, double Dps, double? Quickness,
    double? Alacrity, int? Gaps)
{
    public static PullSample From(FightReport fight, int player, int phase)
    {
        ArgumentNullException.ThrowIfNull(fight);
        var metrics = fight.Measurements(player, phase, 0);
        var analysis = fight.Analyze(player, phase, 0);
        double? Coverage(string name) => analysis.Boons.FirstOrDefault(b => b.Name == name)?.Value;
        return new(fight.Date, fight.Outcome, analysis.Review, metrics.Dps ?? throw new InvalidDataException("DPS not reported."),
            Coverage("Quickness"), Coverage("Alacrity"),
            metrics.Timeline.ValueKind == System.Text.Json.JsonValueKind.Array && metrics.Timeline.GetArrayLength() > 1
                ? analysis.Opportunities.Count(row => row.Key == "interval" && row.Name.StartsWith("No damage", StringComparison.Ordinal))
                : null);
    }

    public static Breakdown Compare(PullSample current, IReadOnlyList<PullSample> previous)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(previous);
        if (previous.Count < 2) throw new ArgumentException("At least two prior attempts required.", nameof(previous));
        var rates = previous.Select(p => p.Dps).Order().ToArray();
        var median = (rates[(rates.Length - 1) / 2] + rates[rates.Length / 2]) / 2;
        var diff = current.Dps - median;
        var notes = new List<string>();
        void Coverage(string name, Func<PullSample, double?> select)
        {
            if (select(current) is not double now) return;
            var known = previous.Select(select).OfType<double>().ToArray();
            if (known.Length < 2) return;
            var low = known.Count(v => v < 90);
            if (now < 90 && low >= 2 && low * 2 >= known.Length)
                notes.Add($"{name} below 90% now ({now:0.0}%) and in {low}/{known.Length} measured prior pulls. Check subgroup range during the gaps in Boons. Transitions and group composition matter.");
        }

        Coverage("Quickness", p => p.Quickness);
        Coverage("Alacrity", p => p.Alacrity);
        if (current.Gaps > 0 && previous.Count(p => p.Gaps > 0) >= 2)
            notes.Add("Gaps of at least 3 s recur. Review the timestamps in Opportunities. If the target was vulnerable, practise returning to your next skill after a dodge.");
        if (notes.Count == 0) notes.Add("No repeated pattern established. Check the opening DPS at equal timestamps before adjusting your rotation.");
        string Line(PullSample p) => $"{p.Date}   ·   {p.Outcome}\n{p.Dps:N0} DPS   ·   {p.Length}";
        return new("Recent pulls", diff, $"{diff:+#,0;-#,0;0} vs median",
            $"Selected   {current.Dps:N0} DPS\nPrior median   {median:N0} DPS   ·   {previous.Count} pulls\n\n" +
            string.Join("\n\n", notes) + "\n\nPrior pulls · newest first\n" + string.Join("\n\n", previous.Select(Line)) +
            "\n\nSame character, encounter, phase and reported game build. Gear, role and fight length can differ. The 90% threshold is a review prompt.", "trend");
    }
}
