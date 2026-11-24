using System.Globalization;
using Gw2LegendaryTracker.Core.Collections;
using static Gw2LegendaryTracker.Tests.CollectionTestData;

namespace Gw2LegendaryTracker.Tests;

public sealed class CompassTests
{
    private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl-NL");

    private static StepLocation Target(double x, double y, double? height = null, int mapId = 1) =>
        new(LocationSource.WikiExact, mapId, "Testvallei", x, y, height, "doel");

    // Looking north: in continent coordinates that is y decreasing.
    private static PlayerPose LookingNorth(double x = 1500, double y = 1500, double height = 10) => new(1, x, y, 0, -1, height);

    [Theory]
    [InlineData(1500, 1400, 0)]     // north: ahead
    [InlineData(1600, 1500, 90)]    // east: right
    [InlineData(1500, 1600, 180)]   // south: behind
    [InlineData(1400, 1500, -90)]   // west: left
    public void The_angle_is_clockwise_from_where_the_camera_looks(double x, double y, double expected)
    {
        var reading = Compass.Read(LookingNorth(), Target(x, y));

        Assert.Equal(expected, Math.Abs(expected) == 180 ? Math.Abs(reading.AngleDegrees!.Value) : reading.AngleDegrees!.Value, 6);
        Assert.Equal(100 * WorldMap.MetersPerUnit, reading.DistanceMeters!.Value, 6);
    }

    [Fact]
    public void The_measurement_in_the_game_reads_as_behind_to_the_right()
    {
        // Lion's Arch: camera front (0.94, -0.34, 0.02), player 48855.5/30956.9, Grandmaster Craftsman Hobbs 48845/30966.
        var heading = PlayerPose.HeadingFromCamera(0.94, 0.02);
        var player = new PlayerPose(50, 48855.5, 30956.9, heading.X, heading.Y, 18.1);
        var hobbs = new StepLocation(LocationSource.WikiExact, 50, "Lion's Arch", 48845, 30966, null, "bij Hobbs");

        var reading = Compass.Read(player, hobbs);

        Assert.InRange(reading.AngleDegrees!.Value, 135, 145); // 141 in the game with unrounded values
        Assert.Equal("rechtsachter", Compass.DirectionText(reading.AngleDegrees!.Value));
        Assert.Equal("8 m", Compass.DistanceText(reading.DistanceMeters!.Value, Dutch));
        Assert.Null(reading.HeightDifference);
    }

    [Fact]
    public void A_target_on_another_map_or_without_a_point_has_no_arrow()
    {
        var otherMap = Compass.Read(LookingNorth(), Target(2500, 1500, mapId: 2));
        var zoneOnly = Compass.Read(LookingNorth(), new StepLocation(LocationSource.Zone, 1, "Testvallei", null, null, null, "ergens"));

        Assert.False(otherMap.OnSameMap);
        Assert.Null(otherMap.AngleDegrees);
        Assert.True(zoneOnly.OnSameMap);
        Assert.Null(zoneOnly.DistanceMeters);
    }

    [Fact]
    public void Looking_straight_down_gives_a_distance_but_no_direction()
    {
        var reading = Compass.Read(new PlayerPose(1, 1500, 1500, 0, 0, 0), Target(1600, 1500));

        Assert.Null(reading.AngleDegrees);
        Assert.NotNull(reading.DistanceMeters);
    }

    [Fact]
    public void Height_is_only_mentioned_when_known_and_noticeable()
    {
        Assert.Equal(15, Compass.Read(LookingNorth(height: 10), Target(1500, 1400, 25)).HeightDifference);
        Assert.Equal("15 m hoger", Compass.HeightText(15, Dutch));
        Assert.Equal("8 m lager", Compass.HeightText(-8, Dutch));
        Assert.Null(Compass.HeightText(2, Dutch));
        Assert.Null(Compass.HeightText(null, Dutch));
    }

    [Theory]
    [InlineData(0, "voor je")]
    [InlineData(-20, "voor je")]
    [InlineData(45, "rechtsvoor")]
    [InlineData(-90, "links")]
    [InlineData(130, "rechtsachter")]
    [InlineData(-179, "achter je")]
    public void Directions_are_named_in_eight_sectors(double angle, string expected) =>
        Assert.Equal(expected, Compass.DirectionText(angle));

    [Theory]
    [InlineData(8.4, "8 m")]
    [InlineData(999, "999 m")]
    [InlineData(1250, "1,3 km")]
    public void Distances_are_written_in_meters_or_kilometers(double meters, string expected) =>
        Assert.Equal(expected, Compass.DistanceText(meters, Dutch));
}

public sealed class CollectionRoutePlannerTests
{
    private static RouteStop Stop(string key, double x, double y, int mapId = 1) => new(key, mapId, x, y);

    [Fact]
    public void No_stops_give_no_route() =>
        Assert.Empty(CollectionRoutePlanner.Plan([], World()));

    [Fact]
    public void From_the_player_the_route_walks_to_the_nearest_next_step()
    {
        var stops = new[] { Stop("ver", 1800, 1500), Stop("dichtbij", 1520, 1500), Stop("midden", 1650, 1500) };

        var route = CollectionRoutePlanner.Plan(stops, World(), new RouteStart(1, 1500, 1500));

        Assert.Equal(["dichtbij", "midden", "ver"], route.Select(l => l.Stop.Key));
        Assert.All(route, l => Assert.Null(l.Teleport));
    }

    [Fact]
    public void A_far_step_near_a_waypoint_is_reached_by_teleporting()
    {
        // From (1100,1900) the stop at (1890,1500) is ~885 away; via Oostwaypoint it costs 250 + 14.
        var route = CollectionRoutePlanner.Plan([Stop("oost", 1890, 1500)], World(), new RouteStart(1, 1100, 1900));

        Assert.Equal("Oostwaypoint", Assert.Single(route).Teleport!.Name);
    }

    [Fact]
    public void Without_a_position_a_map_starts_at_the_step_closest_to_a_waypoint()
    {
        var route = CollectionRoutePlanner.Plan([Stop("midden", 1500, 1600), Stop("bij bron", 1120, 1110)], World());

        Assert.Equal("bij bron", route[0].Stop.Key);
        Assert.Equal("Bronwaypoint", route[0].Teleport!.Name);
    }

    [Fact]
    public void Each_map_is_visited_once_starting_with_the_players_map()
    {
        var stops = new[] { Stop("vallei 1", 1200, 1200), Stop("vlakte", 2150, 1150, 2), Stop("vallei 2", 1250, 1250) };

        var route = CollectionRoutePlanner.Plan(stops, World(), new RouteStart(2, 2100, 1100));

        Assert.Equal([2, 1, 1], route.Select(l => l.Stop.MapId));
        Assert.NotNull(route[1].Teleport);
    }

    [Fact]
    public void Without_a_position_the_plans_own_order_picks_the_first_map()
    {
        var stops = new[] { Stop("vlakte", 2150, 1150, 2), Stop("vallei", 1200, 1200) };

        Assert.Equal(2, CollectionRoutePlanner.Plan(stops, World())[0].Stop.MapId);
    }

    [Fact]
    public void Two_opt_never_makes_the_route_longer_than_nearest_neighbour_and_the_result_is_stable()
    {
        var stops = Enumerable.Range(0, 12)
            .Select(i => Stop($"s{i:00}", 1100 + (i * 37 % 800), 1100 + (i * 91 % 800)))
            .ToArray();

        var first = CollectionRoutePlanner.Plan(stops, World(), new RouteStart(1, 1500, 1500));
        var second = CollectionRoutePlanner.Plan(stops, World(), new RouteStart(1, 1500, 1500));

        Assert.Equal(first.Select(l => l.Stop.Key), second.Select(l => l.Stop.Key));
        Assert.Equal(stops.Length, first.Select(l => l.Stop.Key).Distinct().Count());
        Assert.True(Length(first) <= Length(stops) + 1e-9);
    }

    private static double Length(IEnumerable<RouteLeg> route) => Length(route.Select(l => l.Stop).ToArray());

    private static double Length(RouteStop[] stops) =>
        Enumerable.Range(1, stops.Length - 1).Sum(i => WorldMap.Distance(stops[i - 1].X, stops[i - 1].Y, stops[i].X, stops[i].Y));
}

public sealed class CompassPresenterTests
{
    private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl-NL");

    private static readonly StepLocation Leaning = new(LocationSource.WikiExact, 1, "Testvallei", 1500, 1400, null, "bij Leaning Grade", "[&BAEAAAA=]");

    private static GameLink Live(int mapId = 1, double x = 1500, double y = 1500, double frontZ = 1) =>
        new(GameLinkState.Live, new PlayerPosition(mapId, x, y, 0, 10, 0, 0, frontZ));

    [Fact]
    public void On_the_same_map_the_arrow_points_and_the_distance_is_shown()
    {
        // Looking north (map z = 1) at a step 100 units north of the player.
        var view = CompassPresenter.Describe(Live(), Leaning, Dutch);

        Assert.True(view.HasArrow);
        Assert.Equal(0, view.Angle!.Value, 6);
        Assert.Equal("61 m", view.Headline);
        Assert.Equal("voor je", view.Detail);
    }

    [Fact]
    public void Close_by_the_step_is_here()
    {
        var view = CompassPresenter.Describe(Live(y: 1405), Leaning, Dutch);

        Assert.False(view.HasArrow);
        Assert.Equal("Je bent er", view.Headline);
    }

    [Theory]
    [InlineData(GameLinkState.NotRunning, "Start Guild Wars 2 en ga een map in voor het kompas.")]
    [InlineData(GameLinkState.Stale, "Het spel geeft nu geen positie door (laadscherm of karakterkeuze).")]
    public void Without_a_live_game_it_says_where_to_go(GameLinkState state, string detail)
    {
        var view = CompassPresenter.Describe(new GameLink(state, null), Leaning, Dutch);

        Assert.Equal(("Ga naar Testvallei", detail), (view.Headline, view.Detail));
    }

    [Fact]
    public void On_another_map_it_says_to_go_there_and_to_use_the_waypoint()
    {
        var view = CompassPresenter.Describe(Live(mapId: 2), Leaning, Dutch);

        Assert.False(view.HasArrow);
        Assert.Equal("Ga naar Testvallei", view.Headline);
        Assert.Contains("waypoint", view.Detail!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_zone_or_no_place_gives_no_arrow_but_an_explanation()
    {
        var zone = CompassPresenter.Describe(Live(), new StepLocation(LocationSource.Zone, 1, "Testvallei", null, null, null, "ergens in Testvallei"), Dutch);
        var none = CompassPresenter.Describe(Live(), StepLocation.Nowhere("niet aan een plek gebonden"), Dutch);
        var nothing = CompassPresenter.Describe(Live(), null, Dutch);

        Assert.Equal("Ergens in Testvallei", zone.Headline);
        Assert.Contains("markeer hier", zone.Detail!, StringComparison.Ordinal);
        Assert.Equal(("Geen plek op de kaart", "niet aan een plek gebonden"), (none.Headline, none.Detail));
        Assert.Equal("Geen stap met een plek", nothing.Headline);
    }

    [Fact]
    public void A_mark_with_height_says_higher_or_lower()
    {
        var marked = Leaning with { Source = LocationSource.OwnMark, Height = 40 };

        Assert.Equal("voor je · 30 m hoger", CompassPresenter.Describe(Live(), marked, Dutch).Detail);
    }
}
