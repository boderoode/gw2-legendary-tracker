namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>A step with a point on the map that the route visits.</summary>
public sealed record RouteStop(string Key, int MapId, double X, double Y);

/// <summary>One leg of the route.</summary>
/// <param name="Teleport">The waypoint to teleport to first, when that is quicker than walking (always on a new map).</param>
public sealed record RouteLeg(RouteStop Stop, MapPlace? Teleport);

/// <summary>Where the route starts: usually the player's position from MumbleLink.</summary>
public sealed record RouteStart(int MapId, double X, double Y);

/// <summary>
/// Orders the open steps that have a point on the map. Each map is visited once; within a map the route starts at the
/// player or at the best waypoint, then goes to the nearest next step (walking, or teleporting when that is shorter)
/// and is improved with 2-opt. Distances are straight lines: the app does not know the terrain. The result is a good
/// order, not a proven optimum, and always the same for the same input.
/// </summary>
public static class CollectionRoutePlanner
{
    /// <summary>What a teleport costs in continent units (about 150 m): the loading screen and getting going again.</summary>
    public const double TeleportCost = 250;

    public static IReadOnlyList<RouteLeg> Plan(IReadOnlyList<RouteStop> stops, WorldMap world, RouteStart? start = null)
    {
        ArgumentNullException.ThrowIfNull(stops);
        ArgumentNullException.ThrowIfNull(world);
        if (stops.Count == 0)
        {
            return [];
        }

        var byMap = stops.GroupBy(s => s.MapId).ToDictionary(g => g.Key, g => g.ToList());
        var mapOrder = new List<int>();
        var result = new List<RouteLeg>(stops.Count);
        var firstIndex = new Dictionary<int, int>();
        for (var i = stops.Count - 1; i >= 0; i--)
        {
            firstIndex[stops[i].MapId] = i;
        }

        (double X, double Y)? position = start is null ? null : (start.X, start.Y);
        int? current = start is not null && byMap.ContainsKey(start.MapId) ? start.MapId : null;

        // Without a known position, the plan's own order decides where to begin.
        current ??= start is null ? stops[0].MapId : null;
        while (mapOrder.Count < byMap.Count)
        {
            var next = current is { } c && !mapOrder.Contains(c)
                ? c
                : byMap.Keys
                    .Where(m => !mapOrder.Contains(m))
                    .OrderBy(m => position is { } p ? byMap[m].Min(s => WorldMap.Distance(p.X, p.Y, s.X, s.Y)) : 0)
                    .ThenBy(m => firstIndex[m])
                    .First();
            mapOrder.Add(next);
            current = null;
            var legs = PlanMap(byMap[next], world, start is not null && start.MapId == next ? (start.X, start.Y) : null);
            position = (legs[^1].Stop.X, legs[^1].Stop.Y);
            result.AddRange(legs);
        }

        return result;
    }

    private static List<RouteLeg> PlanMap(List<RouteStop> stops, WorldMap world, (double X, double Y)? from)
    {
        var mapId = stops[0].MapId;
        double WalkOrTeleport(double x, double y, RouteStop to) =>
            Math.Min(WorldMap.Distance(x, y, to.X, to.Y), TeleportViaCost(world, mapId, to));

        // Start: from the player, or teleport to the stop that lies closest to a waypoint.
        var remaining = new List<RouteStop>(stops);
        var order = new List<RouteStop>();
        var first = from is { } f
            ? remaining.OrderBy(s => WalkOrTeleport(f.X, f.Y, s)).ThenBy(s => s.Key, StringComparer.Ordinal).First()
            : remaining.OrderBy(s => TeleportViaCost(world, mapId, s)).ThenBy(s => s.Key, StringComparer.Ordinal).First();
        order.Add(first);
        remaining.Remove(first);
        while (remaining.Count > 0)
        {
            var last = order[^1];
            var next = remaining.OrderBy(s => WalkOrTeleport(last.X, last.Y, s)).ThenBy(s => s.Key, StringComparer.Ordinal).First();
            order.Add(next);
            remaining.Remove(next);
        }

        TwoOpt(order, (a, b) => WalkOrTeleport(a.X, a.Y, b));

        var legs = new List<RouteLeg>(order.Count);
        for (var i = 0; i < order.Count; i++)
        {
            var stop = order[i];
            MapPlace? teleport;
            if (i == 0)
            {
                var walk = from is { } p ? WorldMap.Distance(p.X, p.Y, stop.X, stop.Y) : double.PositiveInfinity;
                teleport = walk <= TeleportViaCost(world, mapId, stop) ? null : world.NearestWaypoint(mapId, stop.X, stop.Y);
            }
            else
            {
                var previous = order[i - 1];
                teleport = WorldMap.Distance(previous.X, previous.Y, stop.X, stop.Y) <= TeleportViaCost(world, mapId, stop)
                    ? null
                    : world.NearestWaypoint(mapId, stop.X, stop.Y);
            }

            legs.Add(new RouteLeg(stop, teleport));
        }

        return legs;
    }

    private static double TeleportViaCost(WorldMap world, int mapId, RouteStop to) =>
        world.NearestWaypoint(mapId, to.X, to.Y) is { } w ? TeleportCost + WorldMap.Distance(w.X, w.Y, to.X, to.Y) : double.PositiveInfinity;

    /// <summary>Reverses parts of an open path while that makes it shorter; the first stop stays first.</summary>
    private static void TwoOpt(List<RouteStop> order, Func<RouteStop, RouteStop, double> cost)
    {
        double Length() => Enumerable.Range(1, order.Count - 1).Sum(i => cost(order[i - 1], order[i]));

        var best = Length();
        var improved = true;
        var rounds = 0;
        while (improved && rounds++ < 50)
        {
            improved = false;
            for (var i = 1; i < order.Count - 1; i++)
            {
                for (var k = i + 1; k < order.Count; k++)
                {
                    order.Reverse(i, k - i + 1);
                    var length = Length();
                    if (length < best - 1e-9)
                    {
                        best = length;
                        improved = true;
                    }
                    else
                    {
                        order.Reverse(i, k - i + 1);
                    }
                }
            }
        }
    }
}
