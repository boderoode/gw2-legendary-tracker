namespace Gw2LegendaryTracker.Core.Collections;

public enum PlaceKind
{
    Waypoint,
    Landmark,
    Vista,
    Unlock,
    Heart,
    Sector,
}

/// <summary>A named point of the official map data (<c>/v2/continents/1/floors/1</c>), in continent coordinates.</summary>
public sealed record MapPlace(string Name, PlaceKind Kind, int MapId, double X, double Y, string? ChatLink);

/// <summary>A map's own rectangle in map coordinates (inches): x grows east, y grows north.</summary>
public sealed record MapRect(double Left, double Bottom, double Right, double Top);

/// <summary>A map with its rectangle in continent coordinates (left/top is the smallest x/y).</summary>
/// <param name="Inner">The map's <c>map_rect</c>, to place positions from MumbleLink and marker packs; <c>null</c> if unknown.</param>
public sealed record MapArea(int MapId, string Name, double Left, double Top, double Right, double Bottom, MapRect? Inner = null)
{
    private const double InchesPerMeter = 1 / 0.0254;

    /// <summary>
    /// A position in the map's own space (meters, as MumbleLink and marker packs give it: x east, z north) in continent
    /// coordinates; <c>null</c> when the map's rectangle is unknown.
    /// </summary>
    public (double X, double Y)? ToContinent(double xMeters, double zMeters)
    {
        if (Inner is not { } r || r.Right <= r.Left || r.Top <= r.Bottom)
        {
            return null;
        }

        var x = Left + (((xMeters * InchesPerMeter) - r.Left) * (Right - Left) / (r.Right - r.Left));
        var y = Top + ((r.Top - (zMeters * InchesPerMeter)) * (Bottom - Top) / (r.Top - r.Bottom));
        return (x, y);
    }

    public bool Contains(double x, double y) => x >= Left && x <= Right && y >= Top && y <= Bottom;

    public double Area => (Right - Left) * (Bottom - Top);

    public (double X, double Y) Center => ((Left + Right) / 2, (Top + Bottom) / 2);
}

/// <summary>The maps and named places of Tyria, to turn names from the wiki into coordinates.</summary>
public sealed class WorldMap
{
    /// <summary>Continent units are 24 inches; MumbleLink and marker packs use meters.</summary>
    public const double MetersPerUnit = 24 * 0.0254;

    private readonly Dictionary<string, MapArea> _mapsByName;
    private readonly Dictionary<int, MapArea> _mapsById;
    private readonly ILookup<string, MapPlace> _placesByName;
    private readonly ILookup<int, MapPlace> _waypointsByMap;

    public WorldMap(IEnumerable<MapArea> maps, IEnumerable<MapPlace> places)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(places);
        Maps = [.. maps.Where(m => m.Right > m.Left && m.Bottom > m.Top)];
        Places = [.. places];
        _mapsById = Maps.GroupBy(m => m.MapId).ToDictionary(g => g.Key, g => g.First());

        // Some names belong to more than one map (a city and its instanced copy); the map with the most places is the
        // open-world one people mean.
        var placeCount = Places.GroupBy(p => p.MapId).ToDictionary(g => g.Key, g => g.Count());
        _mapsByName = Maps
            .GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(m => placeCount.GetValueOrDefault(m.MapId)).ThenBy(m => m.MapId).First(),
                StringComparer.OrdinalIgnoreCase);
        _placesByName = Places.ToLookup(p => p.Name, StringComparer.OrdinalIgnoreCase);
        _waypointsByMap = Places.Where(p => p.Kind == PlaceKind.Waypoint).ToLookup(p => p.MapId);
    }

    public IReadOnlyList<MapArea> Maps { get; }

    public IReadOnlyList<MapPlace> Places { get; }

    public bool IsEmpty => Maps.Count == 0;

    public MapArea? MapNamed(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : _mapsByName.GetValueOrDefault(name.Trim());

    public MapArea? MapWithId(int mapId) => _mapsById.GetValueOrDefault(mapId);

    /// <summary>The map that contains the point: the preferred one if it does, otherwise the smallest that does.</summary>
    public MapArea? MapAt(double x, double y, MapArea? preferred = null)
    {
        if (preferred is not null && preferred.Contains(x, y))
        {
            return preferred;
        }

        return Maps.Where(m => m.Contains(x, y)).OrderBy(m => m.Area).ThenBy(m => m.MapId).FirstOrDefault();
    }

    /// <summary>Named places on one map; a point of interest before an area, so "near X" points at X itself.</summary>
    public IEnumerable<MapPlace> PlacesNamed(string name, int mapId) =>
        _placesByName[name.Trim()].Where(p => p.MapId == mapId).OrderBy(p => p.Kind == PlaceKind.Sector).ThenBy(p => p.Kind);

    public IEnumerable<MapPlace> PlacesOn(int mapId) => Places.Where(p => p.MapId == mapId);

    public MapPlace? NearestWaypoint(int mapId, double x, double y) =>
        _waypointsByMap[mapId].OrderBy(w => Distance(w.X, w.Y, x, y)).ThenBy(w => w.Name, StringComparer.Ordinal).FirstOrDefault();

    public static double Distance(double x1, double y1, double x2, double y2)
    {
        var dx = x2 - x1;
        var dy = y2 - y1;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
