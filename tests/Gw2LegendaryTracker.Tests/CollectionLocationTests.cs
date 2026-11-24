using Gw2LegendaryTracker.Core.Collections;
using static Gw2LegendaryTracker.Tests.CollectionTestData;

namespace Gw2LegendaryTracker.Tests;

public sealed class WikiCollectionParserTests
{
    [Fact]
    public void Collection_rows_give_the_item_page_and_the_zone_in_order()
    {
        var rows = WikiCollectionParser.CollectionRows(CollectionPage);

        Assert.Equal(["Oude Steen (trophy)", "Grotkaart", "Gesmede Kop", "Fractalkristal"], rows.Select(r => r.Page));
        Assert.Equal(["Testvallei", "Tarir, the Forgotten City", null, "Fractals of the Mists"], rows.Select(r => r.Zone));
        Assert.Equal("Oude Steen", rows[0].Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("geen tabel hier {{collection table row}}")]
    [InlineData("{{collection table row | | col1 = [[X]] }}")]
    public void Pages_without_rows_give_no_rows(string? wikitext) =>
        Assert.Empty(WikiCollectionParser.CollectionRows(wikitext));

    [Fact]
    public void An_item_page_gives_its_hint_acquisition_links_and_id()
    {
        var page = WikiCollectionParser.Page(ItemPage(
            "Take a rubbing near [[Scheve Helling]] in [[Testvallei]].",
            "* Talk to [[Oude Wachter|the old guard]] next to the [[Scheve Helling]].\n* See [[File:Map.png]] and [[Testvallei#North|the north]]."));

        Assert.Equal(70001, page.ItemId);
        Assert.StartsWith("Take a rubbing", page.Hint, StringComparison.Ordinal);
        Assert.DoesNotContain("Notes", page.Acquisition, StringComparison.Ordinal);
        Assert.Equal(["Scheve Helling", "Testvallei", "Oude Wachter"], page.Links);
        Assert.Null(page.Coordinates);
        Assert.Contains("Talk to the old guard next to the Scheve Helling.", page.PlainText, StringComparison.Ordinal);
    }

    [Fact]
    public void Coordinates_in_an_infobox_are_read_with_a_decimal_point()
    {
        var page = WikiCollectionParser.Page(NpcPage(48845.5, 30966));

        Assert.Equal((48845.5, 30966.0), page.Coordinates);
        Assert.Null(page.ItemId);
    }

    [Theory]
    [InlineData("| coordinates = [abc, 1]")]
    [InlineData("| coordinates = 12, 34")]
    [InlineData("")]
    public void Bad_or_missing_coordinates_are_ignored(string infobox) =>
        Assert.Null(WikiCollectionParser.Page(infobox).Coordinates);

    [Fact]
    public void A_redirect_names_its_target()
    {
        Assert.Equal("Oude Wachter", WikiCollectionParser.RedirectTarget("#REDIRECT [[Oude Wachter]]"));
        Assert.Equal("Oude Wachter", WikiCollectionParser.RedirectTarget("#redirect [[Oude Wachter#Locatie]]"));
        Assert.Null(WikiCollectionParser.RedirectTarget("Gewone tekst over [[Oude Wachter]]."));
        Assert.Null(WikiCollectionParser.RedirectTarget(null));
    }

    [Fact]
    public void Garbage_never_throws()
    {
        var page = WikiCollectionParser.Page("{{{{ [[ ]] == Acquisition == [[");

        Assert.Null(page.ItemId);
        Assert.Empty(page.Links);
    }
}

public sealed class StepLocatorTests
{
    private static async Task<StepLocation> Locate(string itemPage, string? zone, Dictionary<string, string>? pages = null, FakeWiki? wiki = null)
    {
        wiki ??= new FakeWiki(pages ?? []);
        var locator = new StepLocator(World(), wiki.GetAsync);
        return await locator.LocateAsync(WikiCollectionParser.Page(itemPage), zone);
    }

    [Fact]
    public async Task Coordinates_on_the_item_page_are_exact_and_come_with_the_nearest_waypoint()
    {
        var location = await Locate(ItemPage("Found here.", extra: "| coordinates = [1880, 1520]"), "Testvallei");

        Assert.Equal(LocationSource.WikiExact, location.Source);
        Assert.Equal((1, 1880.0, 1520.0), (location.MapId!.Value, location.X!.Value, location.Y!.Value));
        Assert.Equal("exact volgens de wiki", location.Label);
        Assert.Equal("[&BAIAAAA=]", location.Waypoint);
        Assert.True(location.HasPoint);
    }

    [Fact]
    public async Task A_linked_npc_page_with_coordinates_gives_an_exact_place()
    {
        var location = await Locate(
            ItemPage("Ask [[Oude Wachter]] in [[Testvallei]]."),
            "Testvallei",
            new() { ["Oude Wachter"] = NpcPage(1310, 1690) });

        Assert.Equal(LocationSource.WikiExact, location.Source);
        Assert.Equal("bij Oude Wachter", location.Label);
        Assert.Equal(1310, location.X);
    }

    [Fact]
    public async Task A_redirect_is_followed_once()
    {
        var location = await Locate(
            ItemPage("Ask [[Wachter]]."),
            "Testvallei",
            new() { ["Wachter"] = "#REDIRECT [[Oude Wachter]]", ["Oude Wachter"] = NpcPage(1310, 1690) });

        Assert.Equal(LocationSource.WikiExact, location.Source);
        Assert.Equal("bij Wachter", location.Label);
    }

    [Fact]
    public async Task Coordinates_outside_the_zone_are_never_trusted()
    {
        // The NPC page is about someone on another map; the step must stay in its own zone.
        var location = await Locate(
            ItemPage("Ask [[Oude Wachter]] near the [[Scheve Helling]].", extra: "| coordinates = [2500, 1500]"),
            "Testvallei",
            new() { ["Oude Wachter"] = NpcPage(2600, 1600) });

        Assert.Equal(LocationSource.WikiPlace, location.Source);
        Assert.Equal("in de buurt van Scheve Helling", location.Label);
    }

    [Fact]
    public async Task A_linked_place_prefers_the_landmark_over_the_area_with_the_same_name()
    {
        var location = await Locate(ItemPage("Near the [[Scheve Helling]]."), "Testvallei");

        Assert.Equal(LocationSource.WikiPlace, location.Source);
        Assert.Equal((1500.0, 1500.0), (location.X!.Value, location.Y!.Value));
        Assert.Equal("[&BAIAAAA=]", location.Waypoint); // Oostwaypoint (400 away) is nearer than Bronwaypoint (566).
    }

    [Fact]
    public async Task A_place_mentioned_without_a_link_is_found_in_the_zone()
    {
        var location = await Locate(ItemPage("Search the cave called Stille Grot."), "Testvallei");

        Assert.Equal(LocationSource.WikiPlace, location.Source);
        Assert.Equal("in de buurt van Stille Grot", location.Label);
    }

    [Fact]
    public async Task Only_the_zone_when_nothing_else_is_known()
    {
        var location = await Locate(ItemPage("Dropped by angry rocks."), "Testvallei");

        Assert.Equal(LocationSource.Zone, location.Source);
        Assert.Equal(1, location.MapId);
        Assert.False(location.HasPoint);
        Assert.Equal("ergens in Testvallei", location.Label);
    }

    [Theory]
    [InlineData("Fractals of the Mists", "in Fractals of the Mists (geen plek in de open wereld)")]
    [InlineData(null, "niet aan een plek gebonden")]
    public async Task Steps_outside_the_open_world_have_no_place(string? zone, string label)
    {
        var location = await Locate(ItemPage("Combine the parts."), zone);

        Assert.Equal(LocationSource.None, location.Source);
        Assert.Equal(label, location.Label);
    }

    [Fact]
    public async Task Without_a_zone_coordinates_find_their_own_map()
    {
        var location = await Locate(ItemPage("Ask [[Oude Wachter]]."), null, new() { ["Oude Wachter"] = NpcPage(2200, 1200) });

        Assert.Equal(2, location.MapId);
        Assert.Equal("Verre Vlakte", location.MapName);
        Assert.Equal("[&BAUAAAA=]", location.Waypoint);
    }

    [Fact]
    public async Task At_most_a_few_linked_pages_are_requested_per_step()
    {
        var wiki = new FakeWiki([]);
        var links = string.Join(" ", Enumerable.Range(1, 12).Select(i => $"[[Pagina {i}]]"));

        await Locate(ItemPage(links), "Testvallei", wiki: wiki);

        Assert.Equal(StepLocator.MaxLinkedPages, wiki.Requests.Count);
    }

    [Fact]
    public async Task Links_to_maps_are_not_requested()
    {
        var wiki = new FakeWiki([]);

        await Locate(ItemPage("Somewhere in [[Testvallei]] or [[Verre Vlakte]]."), "Testvallei", wiki: wiki);

        Assert.Empty(wiki.Requests);
    }
}

public sealed class LocationSelectorTests
{
    private static readonly StepLocation FromWiki = new(LocationSource.Zone, 1, "Testvallei", null, null, null, "ergens in Testvallei");

    [Fact]
    public void An_own_mark_beats_a_pack_marker_and_a_pack_marker_beats_the_wiki()
    {
        var world = World();
        var pack = new PackMarker("Testpack", 9, 2, 1, 0, 5, 0);
        var own = new OwnMark(9, 2, 1, 24 * 0.0254 * 100, 12, 0, DateTimeOffset.UnixEpoch);

        var withOwn = LocationSelector.Choose(FromWiki, pack, own, world);
        var withPack = LocationSelector.Choose(FromWiki, pack, null, world);

        Assert.Equal(LocationSource.OwnMark, withOwn.Source);
        Assert.Equal(12, withOwn.Height);
        Assert.Equal(1600, withOwn.X!.Value, 6);
        Assert.Equal(LocationSource.MarkerPack, withPack.Source);
        Assert.Equal("marker uit Testpack", withPack.Label);
        Assert.Equal((1500.0, 1500.0), (withPack.X!.Value, withPack.Y!.Value));
        Assert.Same(FromWiki, LocationSelector.Choose(FromWiki, null, null, world));
    }

    [Fact]
    public void A_mark_on_an_unknown_map_falls_back_to_the_next_source()
    {
        var own = new OwnMark(9, 2, 999, 0, 0, 0, DateTimeOffset.UnixEpoch);

        Assert.Same(FromWiki, LocationSelector.Choose(FromWiki, null, own, World()));
    }

    [Fact]
    public void Map_space_converts_to_continent_coordinates_like_the_game_does()
    {
        // Measured in the game: Lion's Arch, MumbleLink avatar (-180.7, z 323.7) m, MumbleLink context 48855.5 / 30956.9.
        var lionsArch = new MapArea(50, "Lion's Arch", 48000, 30720, 50432, 32256, new MapRect(-27648, -18432, 30720, 18432));

        var point = lionsArch.ToContinent(-180.7, 323.7)!.Value;

        Assert.Equal(48855.5, point.X, 0);
        Assert.Equal(30956.9, point.Y, 0);
    }

    [Fact]
    public void Without_a_map_rectangle_positions_cannot_be_placed() =>
        Assert.Null(new MapArea(1, "X", 0, 0, 10, 10).ToContinent(1, 1));
}
