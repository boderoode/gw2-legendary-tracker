namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>Event centres are checkpoints, not a terrain mesh. Event order is a suggested itinerary.</summary>
public static class ReturnRoutes
{
    // ArenaNet /v1/event_details.json. Map inches (east, north, down).
    private static readonly (int Id, int Map, double East, double North, double Down, string Hint)[] Events =
    [
        (5786, 1165, -2315.76, -2070.34, -26917.4, "Exorcise the angered spirits haunting Zealot's Overlook."),
        (5786, 1165, -2048.89, -2341.83, -27934.5, "Defeat the spirit of Justiciar Hablion."),
        (5766, 1165, 10598, 4173.64, -18273, "Defeat the jade construct before it drains the bloodstone!"),
        (5766, 1165, 2242.23, -493.033, -15442.8, "Defeat the jade construct before it drains the bloodstone!"),
        (5766, 1165, 7500.39, 1405.35, -12159.3, "Defeat the jade construct before it drains the bloodstone!"),
        (5766, 1165, 29.573, 4867.48, -10493.8, "Defeat the jade construct before it drains the bloodstone!"),
        (5766, 1165, 5670.12, 5727.59, -6839.29, "Defeat the jade constructs before they drain the bloodstone!"),
        (5766, 1165, -11142.9, -1099, -1570.38, "Disperse the Unbound Guardian"),
        (5783, 1175, 6306.76, 408.171, -1428.62, "Protect the energy relays to help Smoosh-a-Tron defeat Vermignus."),
        (5781, 1185, 11351.6, 26781.1, -7458.06, "Defeat the massive earth elemental and stop the Harathi High Sage."),
        (5880, 1263, 6362.72, 5141.58, -730.03, "Defeat Joko's champions to open the path into Palawadan."),
        (5880, 1263, 25862.4, 9418.41, -825.997, "Defeat Awakened Archon Iberu"),
        (5891, 1263, -5259.06, 6312.19, -3447.14, "Break through the main gate of the Mordant Crescent Great Hall."),
        (5891, 1263, -5081.5, 13515.8, -2458.23, "Defeat Warden Amala."),
        (5917, 1271, 3746.15, -7326.56, -42.0132, "The Specimen Chamber"),
        (5875, 1288, -9948.29, -25956.4, -2660.09, "End the plague experiments."),
        (5927, 1301, -26358.9, 27509.3, -1416.72, "Destroy the Death-Branded Shatterer."),
        (5898, 1301, -16319.4, 32479.6, -152.216, "Reach the treasure inside the labyrinthine Inner Keep."),
        (5963, 1301, 42393.2, -10876.3, -4738.33, "Defeat the Branded djinn Vemyen."),
        (5873, 1310, -20531.5, -28278.5, 2391.8, "Use oil reclamation pumps to clean up the spills!"),
        (5873, 1310, -10757.7, -35398, -39.6726, "Defeat Sulypix before it drains your reclaimed oil."),
        (5909, 1310, 27326.4, 34273.7, -14024.8, "Clear the Branded from the keep."),
        (5909, 1310, 30045.3, 38625, -15058.3, "Defeat the Wrathbringer."),
        (5962, 1335, 839.262, 10276.4, -4274.21, "Pass the flame from torch to torch to transport it to the upper brazier."),
        (5962, 1335, 5698.65, 14356.3, -3383.33, "Ignite the effigy with the Sacred Flame!"),
        (6012, 1335, 2724.64, -23624.9, -1495.1, "Capture control points, enable poison wells, and defeat immunized oozes."),
        (6012, 1335, 5243.25, -22987.2, -1487.21, "Defeat the grand champion ooze!"),
        (6020, 1335, 2431.36, 3374.57, -1798.17, "Escort the shaman to Doomlore Shrine."),
        (6020, 1335, 30251.3, 18220.1, -14.3649, "Defend the Flame Legion shaman as he casts his spell to summon Doomlore's Bane by force."),
        (6020, 1335, 30362.6, 17764.5, 20.3975, "Defeat Murakai, Doomlore's Bane"),
        (5968, 1335, 22805.9, -16125.2, -3277.94, "[Group Event] A Concert for the Ages"),
        (5968, 1335, 23872, -16600, -3413, "Stop the haywire concert finale!"),
        (5908, 1343, -29536, 1372.08, -6868.09, "Follow Jhavi into Drakkar's lair."),
        (5908, 1343, -38988.2, -10487.2, -5703.02, "Defeat Drakkar."),
        (5903, 1343, 39370.8, -4206.91, -3429.71, "Help prepare Jora's Keep defenses for an icebrood attack."),
        (5874, 1371, -4970.55, 45640.8, -8103.91, "Destroy the Ruinbringer."),
        (6022, 1371, -14419.7, -8869.11, -3158.22, "Escort Blood and Ash forces to Wolf's Crossing"),
        (6022, 1371, 4461.25, -12650.3, -768.532, "Defeat Vishen, Nicabar, and Ranoah, and seize control of the bridge."),
        (5970, 1371, 4863.42, 33998.1, -7571.25, "Use the allied cannons to destroy the Citadel gate."),
    ];

    public static IReadOnlyList<CollectionStep> Build(CollectionStep step, WorldMap world)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(world);
        var points = new List<CollectionStep>();
        void Add(MapArea area, double x, double y, double? height, string label, string hint)
        {
            if (!area.Contains(x, y)) return;
            var waypoint = world.NearestWaypoint(area.MapId, x, y);
            var location = new StepLocation(LocationSource.RouteArea, area.MapId, area.Name, x, y, height, label, waypoint?.ChatLink);
            points.Add(step with { Location = location, Hint = hint });
        }

        foreach (var e in Events.Where(e => e.Id == step.AchievementId))
        {
            // The event feed lists Grothmar as 1335. Floor 1 and MumbleLink use 1330.
            var area = world.MapWithId(e.Map == 1335 ? 1330 : e.Map);
            if (area?.ToContinent(e.East * 0.0254, e.North * 0.0254) is not { } p) continue;
            Add(area, p.X, p.Y, -e.Down * 0.0254, $"Event area · {e.Hint}", e.Hint);
        }

        if (step.Zone is null || world.MapNamed(step.Zone) is not { } map) return points;
        void Landmark(string name, string hint)
        {
            var place = world.PlacesNamed(name, map.MapId).FirstOrDefault();
            if (place is not null) Add(map, place.X, place.Y, null, name, hint);
        }

        // GW2 Wiki Diving Goggles coordinates. The game does not publish an altitude for these.
        switch (step.AchievementId)
        {
            case 5721:
            case 5822:
                Landmark("Zealot's Overlook Waypoint", "Glide east into the ley line toward the high floating islands. Requires Ley Line Gliding or a flying mount.");
                Add(map, 35789, 30584, null, "Diving island", step.AchievementId == 5721
                    ? "Equip the goggles at the top. Jump straight down through the portal without opening your glider."
                    : "Gather flax here, then look on the island directly north and both levels of the large southern island.");
                break;
            case 5738:
                Landmark("Sorrow's Eclipse Waypoint", "Prepare a Thaw Elixir, then head northeast toward the Bitter Cold.");
                Add(map, 56318, 23585, null, "The Bitter Cold", "Bring a Thaw Elixir. Use the goggles on the cliff and dive into the water.");
                break;
            case 5777:
            case 5800:
                Landmark("Heathen's Hold Waypoint", "Take the northwest thermal tube. Cross the lava and climb the ledge on your right.");
                Add(map, 36599, 41628, null, "Titan's Throat", step.AchievementId == 5800
                    ? "Put on the goggles and aim for the floating bucket below."
                    : "Pass the goggles and collect Oakheart Essence. Jump around the first corner to conserve charges.");
                break;
            case 5782:
                Landmark("Drydock Grotto Waypoint", "Cross the rope bridge and climb the ramps onto the overturned ship.");
                Landmark("SS Topsy-Turvy", "Follow the keel left to the stern. Jump to the cliff and climb right to the first skritt.");
                break;
            case 5946:
                Landmark("Dalada Forest Waypoint", "Go northeast to the cave entrance. Look for a spider or a chili bush.");
                break;
            case 5764:
                Landmark("Red Leaf Retreat Waypoint", "Buy the key to Noran's secret chest from the heart vendor before entering the maze.");
                break;
            case 5793:
                Add(map, 38142, 32922, null, "Prospect Valley wreckage", "Climb the wreckage to the highest platform by the diving goggles.");
                break;
        }
        return points;
    }
}
