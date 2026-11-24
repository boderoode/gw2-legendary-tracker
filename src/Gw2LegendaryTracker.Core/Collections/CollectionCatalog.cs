using Gw2LegendaryTracker.Core.Gw2;

namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>
/// The collection achievements of the Legendary categories, the maps of Tyria, and where each step of a collection is.
/// Everything is kept locally: collections for a week, the maps and wiki pages for a month. Locating a collection asks
/// the wiki only for pages that are not cached yet.
/// </summary>
public sealed class CollectionCatalog
{
    public static readonly TimeSpan CollectionsMaxAge = TimeSpan.FromDays(7);
    public static readonly TimeSpan WorldMaxAge = TimeSpan.FromDays(30);
    public static readonly TimeSpan WikiMaxAge = TimeSpan.FromDays(30);

    /// <summary>Hints are shown in a line or two; longer text from the wiki is cut.</summary>
    public const int MaxHintLength = 500;

    private readonly IGw2ApiClient _api;
    private readonly ICollectionStore _store;
    private readonly IWikiClient _wiki;
    private readonly TimeProvider _time;
    private IReadOnlyList<CollectionListing> _collections = [];
    private WorldMap? _world;

    public CollectionCatalog(IGw2ApiClient api, ICollectionStore store, IWikiClient wiki, TimeProvider? time = null)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _wiki = wiki ?? throw new ArgumentNullException(nameof(wiki));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Raised after the collections or the maps changed; may be raised on any thread.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<CollectionListing> Collections => Volatile.Read(ref _collections);

    public WorldMap? World => Volatile.Read(ref _world);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var stored = await _store.LoadCollectionsAsync(cancellationToken).ConfigureAwait(false);
        var world = await _store.LoadWorldAsync(cancellationToken).ConfigureAwait(false);
        Volatile.Write(ref _collections, stored.Collections);
        Volatile.Write(ref _world, world?.World);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Refreshes the collections and the maps when they are old or missing. Throws <see cref="Gw2ApiException"/> on failure.</summary>
    public async Task RefreshIfStaleAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        var stored = await _store.LoadCollectionsAsync(cancellationToken).ConfigureAwait(false);
        if (stored.FetchedUtc is not { } fetched || now - fetched >= CollectionsMaxAge || stored.Collections.Count == 0)
        {
            await RefreshCollectionsAsync(cancellationToken).ConfigureAwait(false);
        }

        var world = await _store.LoadWorldAsync(cancellationToken).ConfigureAwait(false);
        if (world is null || now - world.FetchedUtc >= WorldMaxAge || world.World.IsEmpty)
        {
            var fresh = await _api.GetWorldMapAsync(cancellationToken).ConfigureAwait(false);
            await _store.SaveWorldAsync(fresh, now, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _world, fresh);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The steps of a collection as last located; empty when it was never located.</summary>
    public Task<IReadOnlyList<CollectionStep>> StepsAsync(int achievementId, CancellationToken cancellationToken = default) =>
        _store.LoadStepsAsync(achievementId, cancellationToken);

    /// <summary>
    /// Finds where each step of a collection is: item names from the API, the collection table and item pages from the
    /// wiki, places from the maps. Stored steps younger than a month are used as they are unless <paramref name="force"/>.
    /// </summary>
    /// <param name="progress">Reports how many steps are done.</param>
    public async Task<IReadOnlyList<CollectionStep>> LocateAsync(int achievementId, bool force = false, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var definition = Collections.FirstOrDefault(c => c.Definition.AchievementId == achievementId)?.Definition
            ?? throw new InvalidOperationException("Deze collectie is onbekend. Ververs eerst de collecties.");
        var now = _time.GetUtcNow();
        if (!force && await _store.GetLocatedUtcAsync(achievementId, cancellationToken).ConfigureAwait(false) is { } located && now - located < WikiMaxAge)
        {
            var stored = await _store.LoadStepsAsync(achievementId, cancellationToken).ConfigureAwait(false);
            if (stored.Count == definition.Bits.Count)
            {
                return stored;
            }
        }

        if (World is null)
        {
            await RefreshIfStaleAsync(cancellationToken).ConfigureAwait(false);
        }

        var world = World ?? throw new InvalidOperationException("De kaartgegevens zijn nog niet bekend.");

        // Many steps link the same NPC or place; within one run every page is asked at most once, also when forced.
        var asked = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        async Task<string?> Wiki(string title, CancellationToken token)
        {
            var key = title.Trim().Replace('_', ' ');
            if (!asked.TryGetValue(key, out var text))
            {
                text = await WikitextAsync(key, force, token).ConfigureAwait(false);
                asked[key] = text;
            }

            return text;
        }

        var locator = new StepLocator(world, Wiki);

        var itemIds = definition.Bits.Select(b => b.ItemId).OfType<int>().Distinct().ToList();
        var names = itemIds.Count == 0
            ? new Dictionary<int, string>()
            : (await _api.GetItemsAsync(itemIds, cancellationToken).ConfigureAwait(false)).GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First().Name);

        // The collection table lists the steps with their zone; the item page's infobox id ties a row to a bit.
        var rows = WikiCollectionParser.CollectionRows(await Wiki(definition.Name, cancellationToken).ConfigureAwait(false));
        var pages = new List<(WikiCollectionRow Row, WikiPage Page)>();
        foreach (var row in rows)
        {
            var text = await Wiki(row.Page, cancellationToken).ConfigureAwait(false);
            if (WikiCollectionParser.RedirectTarget(text) is { } target)
            {
                text = await Wiki(target, cancellationToken).ConfigureAwait(false);
            }

            pages.Add((row, WikiCollectionParser.Page(text)));
        }

        var byItem = pages.Where(p => p.Page.ItemId is not null).GroupBy(p => p.Page.ItemId!.Value).ToDictionary(g => g.Key, g => g.First());
        var steps = new List<CollectionStep>(definition.Bits.Count);
        for (var i = 0; i < definition.Bits.Count; i++)
        {
            var bit = definition.Bits[i];
            (WikiCollectionRow Row, WikiPage Page)? match = bit.ItemId is { } id && byItem.TryGetValue(id, out var found)
                ? found
                : pages.Count == definition.Bits.Count ? pages[i] : null;

            var name = (bit.ItemId is { } item ? names.GetValueOrDefault(item) : null) ?? match?.Row.Name ?? bit.Text ?? $"Stap {i + 1}";
            var location = match is { } m
                ? await locator.LocateAsync(m.Page, m.Row.Zone, cancellationToken).ConfigureAwait(false)
                : StepLocation.Nowhere("de wiki zegt niet waar deze stap is");
            var hint = match is { } h ? Shorten(WikiCollectionParser.Plain(h.Page.Hint)) : null;
            steps.Add(new CollectionStep(achievementId, bit, name, match?.Row.Zone, string.IsNullOrEmpty(hint) ? null : hint, location));
            progress?.Report(i + 1);
        }

        await _store.ReplaceStepsAsync(achievementId, steps, now, cancellationToken).ConfigureAwait(false);
        return steps;
    }

    private async Task RefreshCollectionsAsync(CancellationToken cancellationToken)
    {
        var categories = await _api.GetAchievementCategoriesAsync(cancellationToken).ConfigureAwait(false);
        var legendary = categories.Where(c => CollectionGroups.IsLegendaryCategory(c.Name)).ToList();
        var ids = legendary.SelectMany(c => c.AchievementIds).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var definitions = (await _api.GetAchievementsAsync(ids, cancellationToken).ConfigureAwait(false))
            .Where(CollectionGroups.IsCollection)
            .ToDictionary(d => d.AchievementId);
        var listings = legendary
            .SelectMany(c => c.AchievementIds.Select((id, order) => (Id: id, c.Name, Order: order)))
            .Where(x => definitions.ContainsKey(x.Id))
            .GroupBy(x => x.Id)
            .Select(g => g.First())
            .Select(x => new CollectionListing(definitions[x.Id], x.Name, x.Order))
            .ToList();
        if (listings.Count == 0)
        {
            return;
        }

        await _store.SaveCollectionsAsync(listings, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        Volatile.Write(ref _collections, listings);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A wiki page from the local copy when it is recent enough, otherwise from the wiki (and then kept).</summary>
    private async Task<string?> WikitextAsync(string title, bool force, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var cached = await _store.GetWikiPageAsync(title, cancellationToken).ConfigureAwait(false);
        if (!force && cached is not null && now - cached.FetchedUtc < WikiMaxAge)
        {
            return cached.Wikitext;
        }

        try
        {
            var text = await _wiki.GetWikitextAsync(title, cancellationToken).ConfigureAwait(false);
            await _store.SaveWikiPageAsync(title, text, now, cancellationToken).ConfigureAwait(false);
            return text;
        }
        catch (Gw2ApiException) when (cached is not null)
        {
            // Offline or the wiki is busy: the older copy is better than nothing.
            return cached.Wikitext;
        }
    }

    private static string Shorten(string text) => text.Length <= MaxHintLength ? text : text[..(MaxHintLength - 1)].TrimEnd() + "…";
}
