using System.Text.Json;

namespace Gw2LegendaryTracker.Core.Collections;

// Snapshot of /v2/achievements for the 23 Return to categories. Each task has its own
// account achievement ID. The episode meta is a summary, never an extra task.
public static class ReturnJourney
{
    private sealed record TaskInfo(int Id, string Name, string Requirement, int Count, int Category);
    private static readonly int[] Episodes = [291,292,295,286,285,290,289,288,287,294,310,309,300,306,307,304,299,298,303,301,305,302,308];
    public static IReadOnlyList<CollectionGroup> Groups { get; } = Load();

    public static CollectionGroup Regalia { get; } = new("Prismatic Champion's Regalia", "Seasons of the Dragons",
        [.. Groups.SelectMany(g => g.Parts)]) { Independent = true };

    private static readonly Dictionary<int, CollectionGroup> ByTask = Groups
        .SelectMany(g => g.Parts.Select(p => (p.AchievementId, Group: g))).ToDictionary(t => t.AchievementId, t => t.Group);

    public static IEnumerable<CollectionGroup> Selection => Groups.Prepend(Regalia);

    internal static (int Done, int Required, HashSet<int> Finished) Progress(CollectionGroup group, HashSet<int> done)
    {
        var complete = new HashSet<int>();
        var count = 0;
        var total = 0;
        foreach (var episode in group == Regalia ? Groups : [group])
        {
            var required = episode.RequiredCount ?? episode.StepCount;
            var achieved = episode.Parts.Count(p => done.Contains(p.AchievementId));
            total += required;
            count += Math.Min(achieved, required);
            if (achieved >= required) complete.UnionWith(episode.Parts.Select(p => p.AchievementId));
        }
        return (count, total, complete);
    }

    private static List<CollectionGroup> Load()
    {
        using var stream = typeof(ReturnJourney).Assembly.GetManifestResourceStream("ReturnObjectives.json")!;
        var data = JsonSerializer.Deserialize<TaskInfo[]>(stream, JsonSerializerOptions.Web)!;
        return Episodes.Select(id =>
        {
            var tasks = data.Where(t => t.Category == id).ToList();
            var meta = tasks.Single(t => t.Requirement.Contains("achievements", StringComparison.Ordinal));
            return new CollectionGroup(meta.Name, "Prismatic Champion's Regalia", [.. tasks.Where(t => t != meta)
                .Select(t => new CollectionDefinition(t.Id, t.Name, t.Requirement.Replace("  ", $" {t.Count} ", StringComparison.Ordinal),
                    false, [new CollectionBit(0, null, t.Name)]))]) { Independent = true, RequiredCount = meta.Count };
        }).ToList();
    }

    public static CollectionStep Locate(CollectionGroup group, CollectionDefinition task, WorldMap world)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(world);
        var episode = ByTask[task.AchievementId];
        var zone = episode.Name["Return to ".Length..].TrimEnd(' ', '1', '2');
        zone = zone switch
        {
            "Silverwastes" => "The Silverwastes",
            "the Dragonstorm" or "the Eye of the North" => "Eye of the North",
            _ => zone.StartsWith("the ", StringComparison.Ordinal) ? zone[4..] : zone,
        };
        var map = world.MapNamed(zone);
        var hint = task.Description;
        var location = StepLocation.Nowhere("Story journal or instance");
        if (map is not null && !hint.StartsWith("Complete the mission", StringComparison.Ordinal))
        {
            // Prefer a named landmark to a sector. A staging waypoint is not the event itself.
            var anchor = task.AchievementId switch
            {
                5721 => "Soulkeeper's Airship Waypoint",
                5766 => "Depths of the Maw Waypoint",
                5786 => "Colosseum of the Faithful",
                5880 => "Palawadan",
                5909 => "Thunderhead Keep",
                5970 => "Frost Citadel",
                6022 => "Wolf's Crossing",
                _ => null,
            };
            var place = world.PlacesOn(map.MapId)
                .Where(p => p.Name.Length >= 5 && (anchor is null
                    ? hint.Contains(p.Name, StringComparison.OrdinalIgnoreCase)
                    : p.Name.StartsWith(anchor, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(p => p.Name.Length).FirstOrDefault();
            location = place is null
                ? new StepLocation(LocationSource.Zone, map.MapId, zone, null, null, null, zone)
                : new StepLocation(LocationSource.RouteArea, map.MapId, zone, place.X, place.Y, null,
                    $"Start near {place.Name}", world.NearestWaypoint(map.MapId, place.X, place.Y)?.ChatLink);
        }
        var step = new CollectionStep(task.AchievementId, task.Bits[0], task.Name, zone, hint, location);
        var route = ReturnRoutes.Build(step, world);
        return route.Count > 0 ? route[0] : step;
    }
}
