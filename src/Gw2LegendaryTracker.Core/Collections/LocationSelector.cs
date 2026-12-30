namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>A position the player saved for a step with "markeer hier", in the map's own space as MumbleLink gives it.</summary>
/// <param name="XMeters">East, in meters.</param>
/// <param name="Height">Up, in meters.</param>
/// <param name="ZMeters">North, in meters.</param>
public sealed record OwnMark(int AchievementId, int Bit, int MapId, double XMeters, double Height, double ZMeters, DateTimeOffset CreatedUtc)
{
    public string Key => StepKeys.Of(AchievementId, Bit);
}

/// <summary>A marker from an imported marker pack, tied to a step by the pack's achievement id and bit.</summary>
public sealed record PackMarker(string Pack, int AchievementId, int Bit, int MapId, double XMeters, double Height, double ZMeters)
{
    public string Key => StepKeys.Of(AchievementId, Bit);
    public IReadOnlyList<System.Numerics.Vector3>? Trail { get; init; }
}

/// <summary>Picks the best location of a step: an own mark, then a marker pack, then what the wiki gives.</summary>
public static class LocationSelector
{
    public static StepLocation Choose(StepLocation fromWiki, PackMarker? pack, OwnMark? own, WorldMap world)
    {
        ArgumentNullException.ThrowIfNull(fromWiki);
        ArgumentNullException.ThrowIfNull(world);
        if (own is not null && Place(world, own.MapId, own.XMeters, own.ZMeters, own.Height, LocationSource.OwnMark, "jouw markering") is { } mine)
        {
            return mine;
        }

        if (pack is not null && Place(world, pack.MapId, pack.XMeters, pack.ZMeters, pack.Height, LocationSource.MarkerPack, $"marker uit {pack.Pack}") is { } marker)
        {
            return marker;
        }

        return fromWiki;
    }

    /// <summary>A position in a map's own space as a location; <c>null</c> when the map is unknown.</summary>
    public static StepLocation? Place(WorldMap world, int mapId, double xMeters, double zMeters, double height, LocationSource source, string label)
    {
        ArgumentNullException.ThrowIfNull(world);
        var map = world.MapWithId(mapId);
        if (map?.ToContinent(xMeters, zMeters) is not { } point)
        {
            return null;
        }

        return new StepLocation(source, map.MapId, map.Name, point.X, point.Y, height, label, world.NearestWaypoint(map.MapId, point.X, point.Y)?.ChatLink);
    }
}
