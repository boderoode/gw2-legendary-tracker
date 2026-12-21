using System.Globalization;
using Gw2LegendaryTracker.Core.Links;

namespace Gw2LegendaryTracker.Core.Masteries;

public sealed record MasteryInsight(int AchievementId, int PointId, string Region, string Zone, string Name)
{
    public string Expansion => MasteryRegions.DisplayName(Region);
    public string Guide => ItemLinks.Wiki(Name);
    public string Title => Name.Split(" Insight: ", StringSplitOptions.None)[^1];

    public static IReadOnlyList<MasteryInsight> All { get; } = Load();

    private static List<MasteryInsight> Load()
    {
        using var reader = new StreamReader(typeof(MasteryInsight).Assembly.GetManifestResourceStream("MasteryInsights.tsv")!);
        var insights = new List<MasteryInsight>();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            insights.Add(new(int.Parse(fields[0], CultureInfo.InvariantCulture), int.Parse(fields[1], CultureInfo.InvariantCulture),
                fields[2], fields[3], fields[4]));
        }
        return insights;
    }

    public bool? Collected(MasteryAccountProgress? progress)
    {
        if (progress == null) return null;
        return progress.Unlocked.Contains(PointId) || progress.Achievements.Any(a => a.Id == AchievementId && a.Done);
    }
}
