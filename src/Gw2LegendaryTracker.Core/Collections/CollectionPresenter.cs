using System.Globalization;

namespace Gw2LegendaryTracker.Core.Collections;

public enum StepState
{
    Done,
    Open,

    /// <summary>The part is hidden in the game until the previous part is done.</summary>
    Locked,
}

/// <summary>A step as the screen shows it: what, its state, and the best known place.</summary>
public sealed record CollectionStepView(CollectionStep Step, int Part, StepState State, StepLocation Location)
{
    public string Key => Step.Key;
}

public sealed record CollectionPartView(CollectionDefinition Definition, int Part, bool IsDone, bool IsLocked, IReadOnlyList<CollectionStepView> Steps)
{
    public int DoneCount => Steps.Count(s => s.State == StepState.Done);

    public string ProgressText => string.Create(CultureInfo.CurrentCulture, $"{DoneCount}/{Steps.Count}");
}

/// <param name="Route">The open steps with a point on the map, in the order to do them.</param>
/// <param name="Elsewhere">Open steps without a point: only a zone, or not tied to a place (crafting, drops, instances).</param>
/// <param name="Next">The step to do now: the first of the route, otherwise the first other open step.</param>
public sealed record CollectionView(
    string Name,
    IReadOnlyList<CollectionPartView> Parts,
    int DoneCount,
    int TotalCount,
    IReadOnlyList<RouteLeg> Route,
    IReadOnlyList<CollectionStepView> Elsewhere,
    CollectionStepView? Next,
    bool KnowsProgress)
{
    public double Progress => TotalCount == 0 ? 0 : (double)DoneCount / TotalCount;

    public string ProgressText => string.Create(CultureInfo.CurrentCulture, $"{Math.Round(Progress * 100):0}% · {DoneCount}/{TotalCount} steps");

    public CollectionStepView? StepFor(RouteLeg leg) => Parts.SelectMany(p => p.Steps).FirstOrDefault(s => s.Key == leg.Stop.Key);
}

/// <summary>Puts a collection's steps, the account's progress, marks and the maps together into what the screen shows.</summary>
public static class CollectionPresenter
{
    /// <param name="steps">Located steps per achievement id; a part that was not located yet shows its bits without places.</param>
    /// <param name="progress">The account's done bits; <c>null</c> when unknown (then nothing counts as done or locked).</param>
    /// <param name="start">Where the player is, to start the route there.</param>
    public static CollectionView Build(
        CollectionGroup group,
        IReadOnlyDictionary<int, IReadOnlyList<CollectionStep>> steps,
        AccountCollectionProgress? progress,
        IReadOnlyDictionary<string, OwnMark> ownMarks,
        IReadOnlyDictionary<string, PackMarker> packMarkers,
        WorldMap world,
        RouteStart? start = null)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(ownMarks);
        ArgumentNullException.ThrowIfNull(packMarkers);
        ArgumentNullException.ThrowIfNull(world);

        var parts = new List<CollectionPartView>();
        var previousDone = true;
        for (var p = 0; p < group.Parts.Count; p++)
        {
            var definition = group.Parts[p];
            var account = progress?.Of(definition.AchievementId);
            var partDone = account?.Done == true;
            var locked = !group.Independent && progress is not null && !previousDone && !partDone;
            var doneBits = account?.Bits.ToHashSet() ?? [];
            var located = steps.GetValueOrDefault(definition.AchievementId)?.ToDictionary(s => s.Bit.Index) ?? [];

            var views = definition.Bits.Select(bit =>
            {
                var step = located.GetValueOrDefault(bit.Index)
                    ?? new CollectionStep(definition.AchievementId, bit, bit.Text ?? $"Step {bit.Index + 1}", null, null, StepLocation.Nowhere("location pending"));
                var state = partDone || (!group.Independent && doneBits.Contains(bit.Index)) ? StepState.Done : locked ? StepState.Locked : StepState.Open;
                var location = LocationSelector.Choose(step.Location, packMarkers.GetValueOrDefault(step.Key), ownMarks.GetValueOrDefault(step.Key), world);
                return new CollectionStepView(step, p + 1, state, location);
            }).ToList();

            parts.Add(new CollectionPartView(definition, p + 1, partDone, locked, views));
            previousDone = partDone;
        }

        var open = parts.SelectMany(p => p.Steps).Where(s => s.State == StepState.Open).ToList();
        var doneCount = parts.Sum(p => p.DoneCount);
        var totalCount = parts.Sum(p => p.Steps.Count);
        if (group.Independent)
        {
            var progressByEpisode = ReturnJourney.Progress(group,
                parts.Where(p => p.IsDone).Select(p => p.Definition.AchievementId).ToHashSet());
            doneCount = progressByEpisode.Done;
            totalCount = progressByEpisode.Required;
            open.RemoveAll(s => progressByEpisode.Finished.Contains(s.Step.AchievementId));
        }
        var stops = open.Where(s => s.Location.HasPoint)
            .Select(s => new RouteStop(s.Key, s.Location.MapId!.Value, s.Location.X!.Value, s.Location.Y!.Value))
            .ToList();
        var route = CollectionRoutePlanner.Plan(stops, world, start);
        var elsewhere = open.Where(s => !s.Location.HasPoint).ToList();
        var next = route.Count > 0 ? open.First(s => s.Key == route[0].Stop.Key) : elsewhere.FirstOrDefault();

        return new CollectionView(
            group.Name,
            parts,
            doneCount,
            totalCount,
            route,
            elsewhere,
            next,
            progress is not null);
    }

    /// <summary>What the screen says about where a step is, e.g. "Dredgehaunt Cliffs · bij Leaning Grade".</summary>
    public static string WhereText(StepLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return location.MapName is { } map && !location.Label.Contains(map, StringComparison.OrdinalIgnoreCase)
            ? $"{map} · {location.Label}"
            : location.Label;
    }

    /// <summary>A short name of the source for the screen, so precision is never a guess.</summary>
    public static string SourceText(LocationSource source) => source switch
    {
        LocationSource.OwnMark => "personal marker",
        LocationSource.MarkerPack => "marker pack",
        LocationSource.WikiExact => "exact (wiki)",
        LocationSource.WikiPlace => "nearby (wiki)",
        LocationSource.Zone => "zone only",
        LocationSource.RouteArea => "starting area",
        _ => "no location",
    };
}
