using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Gw2;
using Gw2LegendaryTracker.Infrastructure.Persistence;
using static Gw2LegendaryTracker.Tests.CollectionTestData;

namespace Gw2LegendaryTracker.Tests;

/// <summary>A wiki that knows a few pages, counts requests and can fail.</summary>
internal sealed class FakeWikiClient(Dictionary<string, string> pages) : IWikiClient
{
    public List<string> Requests { get; } = [];

    public Exception? Failure { get; set; }

    public Task<string?> GetWikitextAsync(string title, CancellationToken cancellationToken = default)
    {
        Requests.Add(title);
        return Failure is not null
            ? Task.FromException<string?>(Failure)
            : Task.FromResult(pages.TryGetValue(title, out var text) ? text : null);
    }
}

internal sealed class MutableTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed class CollectionGroupsTests
{
    [Theory]
    [InlineData("Astralaria III: The Mechanism", "Astralaria", 3)]
    [InlineData("Astralaria IV: The Cosmos", "Astralaria", 4)]
    [InlineData("Chuka and Champawat II: Ambush", "Chuka and Champawat", 2)]
    [InlineData("The Bifrost I: The Experimental Staff", "The Bifrost", 1)]
    [InlineData("Een collectie zonder deel", "Een collectie zonder deel", 1)]
    public void Names_split_into_journey_and_part(string name, string group, int part) =>
        Assert.Equal((group, part), CollectionGroups.Split(name));

    [Fact]
    public void Only_collections_with_steps_count_and_not_the_crafting_record()
    {
        Assert.True(CollectionGroups.IsCollection(new CollectionDefinition(1, "Astralaria I: The Device", "", false, [new(0, 1, null)])));
        Assert.False(CollectionGroups.IsCollection(new CollectionDefinition(2, "Legendary Weapon: Astralaria", "", false, [new(0, 1, null)])));
        Assert.False(CollectionGroups.IsCollection(new CollectionDefinition(3, "Leeg I: Niets", "", false, [])));
        Assert.True(CollectionGroups.IsLegendaryCategory("Legendary Weapons"));
        Assert.False(CollectionGroups.IsLegendaryCategory("The Legendary Facets of Aurene"));
    }

    [Fact]
    public void Parts_are_grouped_and_ordered_by_their_number()
    {
        CollectionListing L(int id, string name, int order) => new(new CollectionDefinition(id, name, "", false, [new(0, 1, null)]), "Legendary Weapons", order);

        var groups = CollectionGroups.Group([L(4, "Astralaria IV: The Cosmos", 0), L(1, "Astralaria I: The Device", 3), L(9, "Bolt I: Spark", 1), L(2, "Astralaria II: The Apparatus", 2)]);

        Assert.Equal(["Astralaria", "Bolt"], groups.Select(g => g.Name));
        Assert.Equal([1, 2, 4], groups[0].Parts.Select(p => p.AchievementId));
        Assert.Equal(3, groups[0].StepCount);
    }
}

public sealed class CollectionCatalogTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private static CollectionDefinition Part1 => new(2571, "Testcollectie I: Begin", "", false,
        [new(0, 70001, null), new(1, 70003, null), new(2, null, "Praat met de smid")]);

    private static readonly Dictionary<string, string> Pages = new()
    {
        ["Testcollectie I: Begin"] = """
            {{collection table row | Oude Steen (trophy) | col1 = [[Testvallei]] }}
            {{collection table row | Gesmede Kop }}
            """,
        ["Oude Steen (trophy)"] = ItemPage("Ask [[Oude Wachter]] near the [[Scheve Helling]]."), // ItemPage carries id 70001
        ["Oude Wachter"] = NpcPage(1310, 1690),
        ["Gesmede Kop"] = "{{Item infobox\n| hint = Craft it.\n| id = 70003\n}}",
    };

    private static (CollectionCatalog Catalog, FakeApiClient Api, FakeWikiClient Wiki, MutableTime Time, TempDatabase Temp) Create()
    {
        var api = new FakeApiClient { KnownItems = new() { [70001] = "Oude Steen", [70003] = "Gesmede Kop" } };
        api.AchievementCategories.Add(new AchievementCategory(114, "Legendary Weapons", [2571, 7101]));
        api.AchievementCategories.Add(new AchievementCategory(5, "Daily", [1]));
        api.AchievementDefinitions.Add(Part1);
        api.AchievementDefinitions.Add(new CollectionDefinition(7101, "Legendary Weapon: Testbijl", "", false, [new(0, 1, null)]));
        api.AchievementDefinitions.Add(new CollectionDefinition(1, "Daily thing", "", false, [new(0, 1, null)]));
        var wiki = new FakeWikiClient(Pages);
        var time = new MutableTime(Start);
        var temp = new TempDatabase();
        return (new CollectionCatalog(api, new SqliteCollectionStore(temp.Database), wiki, time), api, wiki, time, temp);
    }

    [Fact]
    public async Task Refreshing_keeps_only_collections_of_the_legendary_categories_and_waits_a_week()
    {
        var (catalog, api, _, time, temp) = Create();
        using var _ = temp;
        await temp.Database.MigrateAsync();

        await catalog.RefreshIfStaleAsync();
        time.Now = Start.AddDays(6);
        await catalog.RefreshIfStaleAsync();

        Assert.Equal([2571], catalog.Collections.Select(c => c.Definition.AchievementId));
        Assert.Equal("Legendary Weapons", catalog.Collections[0].Category);
        Assert.Equal(1, api.WorldMapRequests);
        Assert.NotNull(catalog.World);
    }

    [Fact]
    public async Task Locating_ties_wiki_rows_to_bits_by_item_id_and_names_steps_after_the_items()
    {
        var (catalog, _, _, _, temp) = Create();
        using var _ = temp;
        await temp.Database.MigrateAsync();
        await catalog.RefreshIfStaleAsync();
        var reported = new List<int>();

        var steps = await catalog.LocateAsync(2571, progress: new SyncProgress(reported));

        Assert.Equal(["Oude Steen", "Gesmede Kop", "Praat met de smid"], steps.Select(s => s.Name));
        Assert.Equal(LocationSource.WikiExact, steps[0].Location.Source);
        Assert.Equal("bij Oude Wachter", steps[0].Location.Label);
        Assert.Equal("Testvallei", steps[0].Zone);
        Assert.Equal("Ask Oude Wachter near the Scheve Helling.", steps[0].Hint);
        Assert.Equal("niet aan een plek gebonden", steps[1].Location.Label);
        Assert.Equal("de wiki zegt niet waar deze stap is", steps[2].Location.Label);
        Assert.Equal([1, 2, 3], reported);
        Assert.Equal(steps, await catalog.StepsAsync(2571));
    }

    [Fact]
    public async Task Located_steps_and_wiki_pages_are_reused_and_a_forced_refresh_asks_each_page_once()
    {
        var (catalog, _, wiki, _, temp) = Create();
        using var _ = temp;
        await temp.Database.MigrateAsync();
        await catalog.RefreshIfStaleAsync();

        await catalog.LocateAsync(2571);
        var first = wiki.Requests.Count;
        await catalog.LocateAsync(2571);
        Assert.Equal(first, wiki.Requests.Count);

        wiki.Requests.Clear();
        await catalog.LocateAsync(2571, force: true);
        Assert.Equal(wiki.Requests.Count, wiki.Requests.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task When_the_wiki_fails_the_older_copy_is_used()
    {
        var (catalog, _, wiki, time, temp) = Create();
        using var _ = temp;
        await temp.Database.MigrateAsync();
        await catalog.RefreshIfStaleAsync();
        await catalog.LocateAsync(2571);

        wiki.Failure = new Gw2ApiException(Gw2ApiErrorKind.Offline, "offline");
        time.Now = Start.AddDays(40);
        var steps = await catalog.LocateAsync(2571);

        Assert.Equal(LocationSource.WikiExact, steps[0].Location.Source);
    }

    [Fact]
    public async Task Without_a_copy_a_wiki_failure_is_reported()
    {
        var (catalog, _, wiki, _, temp) = Create();
        using var _ = temp;
        await temp.Database.MigrateAsync();
        await catalog.RefreshIfStaleAsync();
        wiki.Failure = new Gw2ApiException(Gw2ApiErrorKind.Offline, "offline");

        await Assert.ThrowsAsync<Gw2ApiException>(() => catalog.LocateAsync(2571));
    }

    [Fact]
    public async Task An_unknown_collection_cannot_be_located()
    {
        var (catalog, _, _, _, temp) = Create();
        using var _ = temp;
        await temp.Database.MigrateAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.LocateAsync(12345));
    }

    /// <summary>Records progress at once (Progress&lt;T&gt; would post to a thread pool).</summary>
    private sealed class SyncProgress(List<int> into) : IProgress<int>
    {
        public void Report(int value) => into.Add(value);
    }
}

public sealed class CollectionProgressServiceTests
{
    private static async Task<(CollectionProgressService Service, FakeApiClient Api, TempDatabase Temp)> Create()
    {
        var temp = new TempDatabase();
        await temp.Database.MigrateAsync();
        var api = new FakeApiClient();
        api.AchievementCategories.Add(new AchievementCategory(114, "Legendary Weapons", [2571]));
        api.AchievementDefinitions.Add(new CollectionDefinition(2571, "Testcollectie I: Begin", "", false, [new(0, 1, null), new(1, 2, null)]));
        api.AchievementBits.Add(new AccountAchievementBits(2571, false, [1]));
        var store = new SqliteCollectionStore(temp.Database);
        var catalog = new CollectionCatalog(api, store, new FakeWikiClient([]));
        return (new CollectionProgressService(api, store, catalog), api, temp);
    }

    [Fact]
    public async Task Done_steps_are_fetched_for_all_collections_and_stored()
    {
        var (service, api, temp) = await Create();
        using var _ = temp;
        using var __ = service;

        await service.RefreshAsync(TestData.Key, ["account", "progression"]);

        Assert.Equal(CollectionSyncState.Succeeded, service.Status.State);
        Assert.Equal([1], service.Progress!.Of(2571)!.Bits);
        var requested = Assert.Single(api.AchievementBitRequests);
        Assert.Contains(2571, requested);
        Assert.Contains(5786, requested);
        Assert.Equal(243, requested.Distinct().Count());
        Assert.Equal([1], (await new SqliteCollectionStore(temp.Database).LoadProgressAsync())!.Of(2571)!.Bits);
    }

    [Fact]
    public async Task Without_progression_nothing_is_asked_and_old_data_is_not_shown()
    {
        var (service, api, temp) = await Create();
        using var _ = temp;
        using var __ = service;
        await service.RefreshAsync(TestData.Key, ["progression"]);

        await service.RefreshAsync(TestData.Key, ["account"]);

        Assert.Equal(CollectionSyncState.NoPermission, service.Status.State);
        Assert.Null(service.Progress);
        Assert.Single(api.AchievementBitRequests);
    }

    [Fact]
    public async Task A_failed_fetch_keeps_the_last_known_progress()
    {
        var (service, api, temp) = await Create();
        using var _ = temp;
        using var __ = service;
        await service.RefreshAsync(TestData.Key, ["progression"]);

        api.CollectionFailure = new Gw2ApiException(Gw2ApiErrorKind.ServerError, "storing");
        await service.RefreshAsync(TestData.Key, ["progression"]);

        Assert.Equal(CollectionSyncState.Failed, service.Status.State);
        Assert.Equal("storing", service.Status.Error);
        Assert.Equal([1], service.Progress!.Of(2571)!.Bits);
    }
}

public sealed class MarkServiceTests
{
    [Fact]
    public async Task Marks_and_packs_are_kept_in_memory_after_every_change()
    {
        using var temp = new TempDatabase();
        await temp.Database.MigrateAsync();
        using var marks = new MarkService(new SqliteMarkStore(temp.Database));
        var changes = 0;
        marks.Changed += (_, _) => changes++;

        await marks.SetOwnMarkAsync(new OwnMark(2571, 0, 26, 1, 2, 3, DateTimeOffset.UnixEpoch));
        await marks.ReplacePackAsync("Pack", [new PackMarker("Pack", 2571, 1, 26, 4, 5, 6), new PackMarker("Pack", 2571, 1, 26, 7, 8, 9)]);

        Assert.True(marks.OwnMarks.ContainsKey("2571:0"));
        Assert.Equal(4, marks.PackMarkerByStep["2571:1"].XMeters);
        Assert.Equal([("Pack", 2)], marks.Packs);

        await marks.RemoveOwnMarkAsync(2571, 0);
        await marks.RemovePackAsync("Pack");
        Assert.Empty(marks.OwnMarks);
        Assert.Empty(marks.Packs);
        Assert.Equal(4, changes);
    }
}

public sealed class CollectionPresenterTests
{
    private static readonly CollectionDefinition Part1 = new(1, "Test I: A", "", false, [new(0, 10, null), new(1, 11, null), new(2, 12, null)]);
    private static readonly CollectionDefinition Part2 = new(2, "Test II: B", "", true, [new(0, 20, null)]);
    private static readonly CollectionGroup Group = new("Test", "Legendary Weapons", [Part1, Part2]);

    private static Dictionary<int, IReadOnlyList<CollectionStep>> Steps() => new()
    {
        [1] =
        [
            new(1, Part1.Bits[0], "Ver weg", "Testvallei", null, new StepLocation(LocationSource.WikiExact, 1, "Testvallei", 1890, 1500, null, "bij oost")),
            new(1, Part1.Bits[1], "Dichtbij", "Testvallei", null, new StepLocation(LocationSource.WikiPlace, 1, "Testvallei", 1520, 1500, null, "in de buurt van X")),
            new(1, Part1.Bits[2], "Smeden", null, null, StepLocation.Nowhere("niet aan een plek gebonden")),
        ],
    };

    private static CollectionView Build(AccountCollectionProgress? progress, Dictionary<string, OwnMark>? own = null) =>
        CollectionPresenter.Build(Group, Steps(), progress, own ?? [], new Dictionary<string, PackMarker>(), World(), new RouteStart(1, 1500, 1500));

    [Fact]
    public void Done_open_and_locked_steps_follow_the_account()
    {
        var view = Build(new AccountCollectionProgress(DateTimeOffset.UnixEpoch, [new(1, false, [2])]));

        Assert.Equal([StepState.Open, StepState.Open, StepState.Done], view.Parts[0].Steps.Select(s => s.State));
        Assert.True(view.Parts[1].IsLocked);
        Assert.Equal(StepState.Locked, view.Parts[1].Steps[0].State);
        Assert.Equal("location pending", view.Parts[1].Steps[0].Location.Label);
        Assert.Equal((1, 4), (view.DoneCount, view.TotalCount));
        Assert.Equal("25% · 1/4 steps", view.ProgressText);
    }

    [Fact]
    public void The_route_starts_at_the_player_and_steps_without_a_point_are_listed_apart()
    {
        var view = Build(new AccountCollectionProgress(DateTimeOffset.UnixEpoch, []));

        Assert.Equal(["1:1", "1:0"], view.Route.Select(l => l.Stop.Key));
        Assert.Equal("Dichtbij", view.Next!.Step.Name);
        Assert.Equal(["Smeden"], view.Elsewhere.Where(s => s.Part == 1).Select(s => s.Step.Name));
    }

    [Fact]
    public void A_finished_part_unlocks_the_next_one()
    {
        var view = Build(new AccountCollectionProgress(DateTimeOffset.UnixEpoch, [new(1, true, [])]));

        Assert.True(view.Parts[0].IsDone);
        Assert.False(view.Parts[1].IsLocked);
        Assert.Equal(StepState.Open, view.Parts[1].Steps[0].State);
    }

    [Fact]
    public void Without_account_data_nothing_is_done_or_locked()
    {
        var view = Build(null);

        Assert.False(view.KnowsProgress);
        Assert.All(view.Parts.SelectMany(p => p.Steps), s => Assert.Equal(StepState.Open, s.State));
    }

    [Fact]
    public void An_own_mark_moves_a_step_and_says_so()
    {
        var own = new Dictionary<string, OwnMark> { ["1:2"] = new OwnMark(1, 2, 1, 0, 30, 0, DateTimeOffset.UnixEpoch) };

        var smeden = Build(null, own).Parts[0].Steps[2];

        Assert.Equal(LocationSource.OwnMark, smeden.Location.Source);
        Assert.Equal("personal marker", CollectionPresenter.SourceText(smeden.Location.Source));
        Assert.Equal("Testvallei · jouw markering", CollectionPresenter.WhereText(smeden.Location));
    }
}

public sealed class CollectionSyncTests
{
    private static async Task<(Gw2LegendaryTracker.Core.Sync.SyncService Sync, CollectionProgressService Collections, FakeApiClient Api, Gw2LegendaryTracker.Core.State.AppState State, TempDatabase Temp)> Create(bool withKey = true)
    {
        var temp = new TempDatabase();
        await temp.Database.MigrateAsync();
        var api = new FakeApiClient { Token = new Gw2TokenInfo("id", "key", [.. ApiPermissions.Required, ApiPermissions.Progression]) };
        api.AchievementCategories.Add(new AchievementCategory(114, "Legendary Weapons", [2571]));
        api.AchievementDefinitions.Add(new CollectionDefinition(2571, "Test I: A", "", false, [new(0, 1, null)]));
        api.AchievementBits.Add(new AccountAchievementBits(2571, false, [0]));
        var store = new SqliteCollectionStore(temp.Database);
        var collections = new CollectionProgressService(api, store, new CollectionCatalog(api, store, new FakeWikiClient([])));
        var state = new Gw2LegendaryTracker.Core.State.AppState(new FakeSettingsStore(), new Gw2LegendaryTracker.Core.Settings.AppSettings());
        var sync = new Gw2LegendaryTracker.Core.Sync.SyncService(
            api, new FakeApiKeyStore { Key = withKey ? TestData.Key : null }, new FakeSnapshotStore(), state, new Gw2LegendaryTracker.Core.Inventory.InventoryProvider(), collections: collections);
        return (sync, collections, api, state, temp);
    }

    [Fact]
    public async Task A_sync_also_fetches_the_done_collection_steps()
    {
        var (sync, collections, _, state, temp) = await Create();
        using var _ = temp;
        using var __ = collections;
        using var ___ = state;

        await sync.SyncAsync();

        Assert.Equal(Gw2LegendaryTracker.Core.State.SyncPhase.Succeeded, state.SyncStatus.Phase);
        Assert.Equal([0], collections.Progress!.Of(2571)!.Bits);
    }

    [Fact]
    public async Task A_failing_collection_fetch_never_fails_the_sync()
    {
        var (sync, collections, api, state, temp) = await Create();
        using var _ = temp;
        using var __ = collections;
        using var ___ = state;
        await sync.SyncAsync();
        api.CollectionFailure = new Gw2ApiException(Gw2ApiErrorKind.ServerError, "storing");

        await sync.SyncAsync();

        Assert.Equal(Gw2LegendaryTracker.Core.State.SyncPhase.Succeeded, state.SyncStatus.Phase);
        Assert.Equal(CollectionSyncState.Failed, collections.Status.State);
        Assert.Equal([0], collections.Progress!.Of(2571)!.Bits);
    }

    [Fact]
    public async Task Without_known_collections_the_stored_progress_is_never_wiped()
    {
        var (sync, collections, api, state, temp) = await Create();
        using var _ = temp;
        using var __ = collections;
        using var ___ = state;
        var store = new SqliteCollectionStore(temp.Database);
        await store.SaveProgressAsync(new AccountCollectionProgress(DateTimeOffset.UnixEpoch, [new(2571, false, [0])]));
        api.CollectionFailure = new Gw2ApiException(Gw2ApiErrorKind.Offline, "offline");

        await sync.SyncAsync();

        Assert.Equal([0], (await store.LoadProgressAsync())!.Of(2571)!.Bits);
        Assert.Empty(api.AchievementBitRequests);
    }

    [Fact]
    public async Task Refreshing_only_the_collections_needs_a_key()
    {
        var (sync, collections, api, state, temp) = await Create(withKey: false);
        using var _ = temp;
        using var __ = collections;
        using var ___ = state;

        await sync.RefreshCollectionsAsync();

        Assert.Empty(api.AchievementBitRequests);
        Assert.Equal(CollectionSyncState.Never, collections.Status.State);
    }
}
