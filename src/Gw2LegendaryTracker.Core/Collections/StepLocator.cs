namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>
/// Turns what the wiki says about a collection step into a place on the map. In order:
/// coordinates on the item's own page; coordinates on a page it links to (an NPC, event, object or landmark);
/// a linked or mentioned place of the official map data; the zone; nothing.
/// A coordinate outside the step's zone is ignored, so a wrong or ambiguous page never moves a step to another map.
/// </summary>
public sealed class StepLocator
{
    /// <summary>Linked pages followed per step at most, to keep the number of wiki requests small.</summary>
    public const int MaxLinkedPages = 5;

    private const int MinPlainNameLength = 6;

    private readonly WorldMap _world;
    private readonly Func<string, CancellationToken, Task<string?>> _wikitext;

    /// <param name="wikitext">Gets the wikitext of a page, or <c>null</c> when it does not exist.</param>
    public StepLocator(WorldMap world, Func<string, CancellationToken, Task<string?>> wikitext)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _wikitext = wikitext ?? throw new ArgumentNullException(nameof(wikitext));
    }

    public async Task<StepLocation> LocateAsync(WikiPage page, string? zone, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        var zoneMap = _world.MapNamed(zone);

        if (page.Coordinates is { } own && Point(own.X, own.Y, zoneMap) is { } map)
        {
            return Exact(map, own.X, own.Y, "exact volgens de wiki");
        }

        // Links that are not a map: an NPC, event, object or landmark page often has exact coordinates.
        foreach (var link in page.Links.Where(l => _world.MapNamed(l) is null).Take(MaxLinkedPages))
        {
            var linked = await PageAsync(link, cancellationToken).ConfigureAwait(false);
            if (linked?.Coordinates is { } c && Point(c.X, c.Y, zoneMap) is { } linkedMap)
            {
                return Exact(linkedMap, c.X, c.Y, $"bij {WikiCollectionParser.WithoutDisambiguation(link)}");
            }
        }

        if (zoneMap is not null)
        {
            var place = page.Links.SelectMany(l => _world.PlacesNamed(l, zoneMap.MapId)).FirstOrDefault()
                ?? Mentioned(page.PlainText, zoneMap);
            if (place is not null)
            {
                return new StepLocation(
                    LocationSource.WikiPlace, zoneMap.MapId, zoneMap.Name, place.X, place.Y, null,
                    $"in de buurt van {place.Name}",
                    _world.NearestWaypoint(zoneMap.MapId, place.X, place.Y)?.ChatLink);
            }

            return new StepLocation(LocationSource.Zone, zoneMap.MapId, zoneMap.Name, null, null, null, $"ergens in {zoneMap.Name}");
        }

        return StepLocation.Nowhere(string.IsNullOrWhiteSpace(zone)
            ? "niet aan een plek gebonden"
            : $"in {zone.Trim()} (geen plek in de open wereld)");
    }

    private MapArea? Point(double x, double y, MapArea? zoneMap) =>
        zoneMap is not null ? (zoneMap.Contains(x, y) ? zoneMap : null) : _world.MapAt(x, y);

    private StepLocation Exact(MapArea map, double x, double y, string label) =>
        new(LocationSource.WikiExact, map.MapId, map.Name, x, y, null, label, _world.NearestWaypoint(map.MapId, x, y)?.ChatLink);

    /// <summary>A place of the zone named in the text without a link, the longest name first ("Leaning Grade" before "Grade").</summary>
    private MapPlace? Mentioned(string text, MapArea zoneMap) =>
        _world.PlacesOn(zoneMap.MapId)
            .Where(p => p.Name.Length >= MinPlainNameLength && text.Contains(p.Name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Kind == PlaceKind.Sector)
            .ThenByDescending(p => p.Name.Length)
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .FirstOrDefault();

    private async Task<WikiPage?> PageAsync(string title, CancellationToken cancellationToken)
    {
        var text = await _wikitext(title, cancellationToken).ConfigureAwait(false);
        if (WikiCollectionParser.RedirectTarget(text) is { } target)
        {
            text = await _wikitext(target, cancellationToken).ConfigureAwait(false);
        }

        return text is null ? null : WikiCollectionParser.Page(text);
    }
}
