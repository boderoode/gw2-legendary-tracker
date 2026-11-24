using Gw2LegendaryTracker.Core.Collections;

namespace Gw2LegendaryTracker.Tests;

/// <summary>
/// A small invented world and invented wiki pages in the wiki's format. Nothing here is copied from the Guild Wars 2
/// Wiki (its text is GFDL); only the shape of the markup is the same.
/// </summary>
internal static class CollectionTestData
{
    // Map 1: continent 1000..2000 on both axes, map space -12000..12000 inches (24 inches per continent unit).
    public static readonly MapArea Valley = new(1, "Testvallei", 1000, 1000, 2000, 2000, new MapRect(-12000, -12000, 12000, 12000));

    public static readonly MapArea Plains = new(2, "Verre Vlakte", 2000, 1000, 3000, 2000, new MapRect(-12000, -12000, 12000, 12000));

    public static WorldMap World() => new(
        [Valley, Plains],
        [
            new MapPlace("Bronwaypoint", PlaceKind.Waypoint, 1, 1100, 1100, "[&BAEAAAA=]"),
            new MapPlace("Oostwaypoint", PlaceKind.Waypoint, 1, 1900, 1500, "[&BAIAAAA=]"),
            new MapPlace("Scheve Helling", PlaceKind.Sector, 1, 1510, 1490, null),
            new MapPlace("Scheve Helling", PlaceKind.Landmark, 1, 1500, 1500, "[&BAMAAAA=]"),
            new MapPlace("Stille Grot", PlaceKind.Landmark, 1, 1300, 1700, "[&BAQAAAA=]"),
            new MapPlace("Verre waypoint", PlaceKind.Waypoint, 2, 2100, 1100, "[&BAUAAAA=]"),
        ]);

    public const string CollectionPage = """
        [[Testcollectie I]] is a collection.

        == Achievement ==
        {{achievement box}}

        === Collection items ===
        {{collection table header|col1=Zone}}
        {{collection table row | Oude Steen (trophy) | col1 = [[Testvallei]] }}
        {{collection table row | Grotkaart | col1 = [[Tarir, the Forgotten City|Forgotten City]] }}
        {{collection table row |  Gesmede Kop  }}
        {{collection table row | Fractalkristal | col1 = [[Fractals of the Mists]] }}
        {{collection table footer}}
        """;

    public static string ItemPage(string hint, string acquisition = "", string extra = "") => $$$"""
        {{Item infobox
        | hint = {{{hint}}}
        | type = trophy
        | id = 70001
        {{{extra}}}
        }}

        Some text about the item.

        == Acquisition ==
        {{{acquisition}}}

        == Notes ==
        * {{trophyvalue}}
        """;

    public static string NpcPage(double x, double y) => $$$"""
        {{NPC infobox
        | location = Somewhere
        | coordinates = [{{{x.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}, {{{y.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}]
        }}
        A helpful person.
        """;

    /// <summary>A wiki that knows a fixed set of pages and counts how often it was asked.</summary>
    public sealed class FakeWiki(Dictionary<string, string> pages)
    {
        public List<string> Requests { get; } = [];

        public Task<string?> GetAsync(string title, CancellationToken cancellationToken)
        {
            Requests.Add(title);
            return Task.FromResult(pages.TryGetValue(title, out var text) ? text : null);
        }
    }
}
