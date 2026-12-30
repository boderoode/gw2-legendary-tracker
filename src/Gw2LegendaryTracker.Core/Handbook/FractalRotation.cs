namespace Gw2LegendaryTracker.Core.Handbook;

/// <summary>GW2 Wiki calendar, checked December 2026. See docs/handbook.md for the two tables.</summary>
public static class FractalRotation
{
    // Daily islands are keyed by their Tier 1 scales. Recommended runs use an exact scale per tier.
    private static readonly (int[] Islands, int[] Recommended)[] Schedule =
    [
        ([22, 3, 1], [2, 37, 53]),
        ([14, 15, 2], [6, 28, 61]),
        ([13, 6, 16], [10, 32, 65]),
        ([18, 11, 21], [14, 34, 74]),
        ([22, 19, 20], [1, 50, 70]),
        ([13, 2, 4], [15, 48, 60]),
        ([11, 9, 12], [24, 35, 66]),
        ([10, 16, 8], [21, 36, 75]),
        ([21, 5, 1], [7, 40, 67]),
        ([7, 25, 15], [8, 31, 54]),
        ([24, 8, 4], [11, 39, 59]),
        ([14, 13, 22], [18, 27, 64]),
        ([6, 25, 17], [4, 30, 58]),
        ([11, 20, 5], [16, 42, 62]),
        ([18, 10, 23], [5, 47, 68]),
    ];

    public static IReadOnlyList<FractalRun> ForDay(DateOnly utcDay, int tier)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tier, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tier, 4);
        // GW2 reserves February 29 even in a common year and restarts the index on January 1.
        var index = new DateOnly(2000, utcDay.Month, utcDay.Day).DayOfYear - 1;
        var (islands, recommended) = Schedule[index % Schedule.Length];
        var scales = HandbookCatalog.Scales;
        var runs = islands.Select(level => new FractalRun(
            scales.Single(s => s.Tier == tier && s.Guide == scales[level - 1].Guide), false))
            .OrderBy(run => run.Scale.Level).ToList();
        if (tier < 4)
        {
            runs.Add(new FractalRun(scales[recommended[tier - 1] - 1], true));
        }

        return runs;
    }
}

public sealed record FractalRun(FractalScale Scale, bool Recommended)
{
    public bool Selected { get; init; }
    public string Category => Recommended ? "Recommended" : "Daily";
    public string Name => $"{(Selected ? "→  " : "")}{Scale.Level}  ·  {Scale.Guide.Name}";
    public string Requirement => $"{Category}   ·   {Scale.AgonyResistance} AR";
}
