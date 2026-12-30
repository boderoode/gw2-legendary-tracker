namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>One step (achievement bit) of a collection achievement, as <c>/v2/achievements</c> describes it.</summary>
/// <param name="Index">The bit index, the same number <c>/v2/account/achievements</c> reports when it is done.</param>
/// <param name="ItemId">The item to collect, when the bit is an item (most collection steps are).</param>
/// <param name="Text">The text of a text bit; <c>null</c> for item bits.</param>
public sealed record CollectionBit(int Index, int? ItemId, string? Text);

/// <summary>A collection achievement, e.g. <c>Astralaria I: The Device</c>.</summary>
/// <param name="IsHidden">Hidden until the previous part of the collection is done.</param>
public sealed record CollectionDefinition(int AchievementId, string Name, string Description, bool IsHidden, IReadOnlyList<CollectionBit> Bits)
{
    public bool Equals(CollectionDefinition? other) =>
        other is not null
        && AchievementId == other.AchievementId
        && Name == other.Name
        && Description == other.Description
        && IsHidden == other.IsHidden
        && Bits.SequenceEqual(other.Bits);

    public override int GetHashCode() => HashCode.Combine(AchievementId, Name, Bits.Count);
}

/// <summary>Where a step's location comes from, best first. The app always uses the best one it has.</summary>
public enum LocationSource
{
    /// <summary>The player stood there and pressed "markeer hier".</summary>
    OwnMark,

    /// <summary>A marker from a marker pack the player imported.</summary>
    MarkerPack,

    /// <summary>Exact coordinates the wiki gives for the item, or for the NPC, event or object it names.</summary>
    WikiExact,

    /// <summary>A landmark, point of interest or area of the official map data that the wiki names.</summary>
    WikiPlace,

    /// <summary>Only the zone is known.</summary>
    Zone,

    /// <summary>Not tied to a place in the open world: combining, crafting, drops, instances.</summary>
    None,
    RouteArea,
}

/// <summary>Where to go for a step. Coordinates are continent coordinates of floor 1 (as <c>/v2/continents</c>).</summary>
/// <param name="Height">Height above the map's zero in meters, as MumbleLink reports it; only own marks and packs know it.</param>
/// <param name="Label">What the screen says about the place, e.g. "bij Leaning Grade" or "ergens in Dry Top".</param>
/// <param name="Waypoint">The chat code of the nearest waypoint on the same map, to copy into the game chat.</param>
public sealed record StepLocation(
    LocationSource Source,
    int? MapId,
    string? MapName,
    double? X,
    double? Y,
    double? Height,
    string Label,
    string? Waypoint = null)
{
    public bool HasPoint => X is not null && Y is not null && MapId is not null;

    public static StepLocation Nowhere(string label) => new(LocationSource.None, null, null, null, null, null, label);
}

/// <summary>A step with what to collect and where.</summary>
public sealed record CollectionStep(int AchievementId, CollectionBit Bit, string Name, string? Zone, string? Hint, StepLocation Location)
{
    public string Key => StepKeys.Of(AchievementId, Bit.Index);
}

/// <summary>The key that ties own marks, pack markers and progress to one step.</summary>
public static class StepKeys
{
    public static string Of(int achievementId, int bit) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{achievementId}:{bit}");
}
