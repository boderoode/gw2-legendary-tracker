using System.Net;
using System.Text;
using Gw2LegendaryTracker.Core.Acquisition;
using Gw2LegendaryTracker.Core.Crafting;
using Gw2LegendaryTracker.Core.Crafting.Forge;
using Gw2LegendaryTracker.Core.Goals;
using Gw2LegendaryTracker.Core.Gw2;
using Gw2LegendaryTracker.Core.Items;
using Gw2LegendaryTracker.Core.Masteries;
using Gw2LegendaryTracker.Core.Trading;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Core.Sync;

namespace Gw2LegendaryTracker.Tests;

internal static class TestData
{
    /// <summary>Synthetic key with the real shape. Never use a real key in tests.</summary>
    public const string Key = "11111111-2222-3333-4444-55555555555555555555-6666-7777-8888-999999999999";

    public static AccountSnapshot Snapshot(DateTimeOffset? at = null) => new(
        "Test.1234",
        at ?? new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
        [
            new InventoryEntry(19721, 250, InventorySource.Materials),
            new InventoryEntry(30684, 1, InventorySource.Bank),
            new InventoryEntry(19976, 3, InventorySource.Character, "Hero One"),
        ],
        [new WalletEntry(1, 12345), new WalletEntry(23, 40)]);
}

internal sealed class FakeApiKeyStore : IApiKeyStore
{
    public string? Key { get; set; }

    public Task<string?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Key);

    public Task SaveAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        Key = apiKey;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(CancellationToken cancellationToken = default)
    {
        Key = null;
        return Task.CompletedTask;
    }
}

internal sealed class FakeSnapshotStore : ISnapshotStore
{
    public AccountSnapshot? Saved { get; set; }

    public Exception? SaveFailure { get; init; }

    public Task SaveAsync(AccountSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        if (SaveFailure is not null)
        {
            return Task.FromException(SaveFailure);
        }

        Saved = snapshot;
        return Task.CompletedTask;
    }

    public Task<AccountSnapshot?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Saved);
}

internal sealed class FakeApiClient : IGw2ApiClient
{
    public Gw2TokenInfo Token { get; set; } = new("id", "Test key", [.. ApiPermissions.Required]);

    public Exception? Failure { get; set; }

    public TaskCompletionSource? Gate { get; set; }

    public int SnapshotCalls { get; private set; }

    public List<IReadOnlyCollection<int>> ItemRequests { get; } = [];

    /// <summary>When set, only these items exist (id to name); otherwise every id resolves to a synthetic item.</summary>
    public Dictionary<int, string>? KnownItems { get; set; }

    public Dictionary<int, string>? ItemDescriptions { get; set; }

    public Task<IReadOnlyDictionary<int, string>> GetAllCurrencyNamesAsync(CancellationToken cancellationToken = default) =>
        CurrencyFailure is null
            ? Task.FromResult<IReadOnlyDictionary<int, string>>(new Dictionary<int, string>(Currencies))
            : Task.FromException<IReadOnlyDictionary<int, string>>(CurrencyFailure);

    public Dictionary<int, TradingPostPrice> Prices { get; } = [];

    public List<IReadOnlyCollection<int>> PriceRequests { get; } = [];

    public Exception? PriceFailure { get; set; }

    public Task<IReadOnlyList<TradingPostPrice>> GetTradingPostPricesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        PriceRequests.Add(ids);
        if (PriceFailure is not null)
        {
            return Task.FromException<IReadOnlyList<TradingPostPrice>>(PriceFailure);
        }

        return Task.FromResult<IReadOnlyList<TradingPostPrice>>([.. ids.Where(Prices.ContainsKey).Select(id => Prices[id])]);
    }

    public Dictionary<int, string> Currencies { get; } = [];

    public int CurrencyRequests { get; private set; }

    public Exception? CurrencyFailure { get; set; }

    public Task<IReadOnlyDictionary<int, string>> GetCurrencyNamesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        CurrencyRequests++;
        if (CurrencyFailure is not null)
        {
            return Task.FromException<IReadOnlyDictionary<int, string>>(CurrencyFailure);
        }

        return Task.FromResult<IReadOnlyDictionary<int, string>>(ids.Where(Currencies.ContainsKey).ToDictionary(id => id, id => Currencies[id]));
    }

    public List<int> Materials { get; set; } = [];

    public Task<IReadOnlyList<int>> GetMaterialItemIdsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<int>>(Materials);

    public List<int> LegendaryIds { get; set; } = [];

    public Task<IReadOnlyList<int>> GetLegendaryItemIdsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<int>>(LegendaryIds);

    public List<int> RecipeIds { get; set; } = [];

    public Dictionary<int, Recipe> Recipes { get; } = [];

    public List<IReadOnlyCollection<int>> RecipeRequests { get; } = [];

    public Task<IReadOnlyList<int>> GetRecipeIdsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<int>>(RecipeIds);

    public Task<IReadOnlyList<Recipe>> GetRecipesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        RecipeRequests.Add(ids);
        return Task.FromResult<IReadOnlyList<Recipe>>([.. ids.Where(Recipes.ContainsKey).Select(id => Recipes[id])]);
    }

    public Exception? ItemFailure { get; set; }

    public Task<IReadOnlyList<ItemInfo>> GetItemsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ItemRequests.Add(ids);
        if (ItemFailure is not null)
        {
            return Task.FromException<IReadOnlyList<ItemInfo>>(ItemFailure);
        }

        if (KnownItems is not null)
        {
            return Task.FromResult<IReadOnlyList<ItemInfo>>([.. ids.Where(KnownItems.ContainsKey).Select(id => new ItemInfo(id, KnownItems[id], null, "Basic", ItemDescriptions?.GetValueOrDefault(id)))]);
        }

        return Task.FromResult<IReadOnlyList<ItemInfo>>([.. ids.Select(id => new ItemInfo(id, $"Item {id}", $"https://icons/{id}.png", "Rare"))]);
    }

    public Task<Gw2TokenInfo> GetTokenInfoAsync(string apiKey, CancellationToken cancellationToken = default) =>
        Failure is null ? Task.FromResult(Token) : Task.FromException<Gw2TokenInfo>(Failure);

    public async Task<AccountSnapshot> GetAccountSnapshotAsync(string apiKey, DateTimeOffset capturedUtc, CancellationToken cancellationToken = default)
    {
        SnapshotCalls++;
        if (Gate is not null)
        {
            await Gate.Task;
        }

        return TestData.Snapshot(capturedUtc);
    }

    public List<MasteryDefinition> Masteries { get; set; } = [];

    public int MasteryDefinitionCalls { get; private set; }

    public Exception? MasteryDefinitionFailure { get; set; }

    public List<AccountMastery> AccountMasteries { get; set; } = [];

    public AccountMasteryPoints MasteryPoints { get; set; } = new([], []);

    public List<AchievementProgress> Achievements { get; set; } = [];

    /// <summary>Makes every call that needs the "progression" permission fail.</summary>
    public Exception? MasteryFailure { get; set; }

    public int AccountMasteryCalls { get; private set; }

    public List<IReadOnlyCollection<int>> AchievementRequests { get; } = [];

    /// <summary>When set, <see cref="GetMasteriesAsync"/> waits for it, to test overlapping refreshes.</summary>
    public TaskCompletionSource? MasteryDefinitionGate { get; set; }

    public async Task<IReadOnlyList<MasteryDefinition>> GetMasteriesAsync(CancellationToken cancellationToken = default)
    {
        MasteryDefinitionCalls++;
        if (MasteryDefinitionGate is not null)
        {
            await MasteryDefinitionGate.Task;
        }

        return MasteryDefinitionFailure is null ? [.. Masteries] : throw MasteryDefinitionFailure;
    }

    public Task<IReadOnlyList<AccountMastery>> GetAccountMasteriesAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        AccountMasteryCalls++;
        return MasteryFailure is null
            ? Task.FromResult<IReadOnlyList<AccountMastery>>([.. AccountMasteries])
            : Task.FromException<IReadOnlyList<AccountMastery>>(MasteryFailure);
    }

    public Task<AccountMasteryPoints> GetAccountMasteryPointsAsync(string apiKey, CancellationToken cancellationToken = default) =>
        MasteryFailure is null ? Task.FromResult(MasteryPoints) : Task.FromException<AccountMasteryPoints>(MasteryFailure);

    public Task<IReadOnlyList<AchievementProgress>> GetAccountAchievementsAsync(string apiKey, IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        AchievementRequests.Add(ids);
        return MasteryFailure is null
            ? Task.FromResult<IReadOnlyList<AchievementProgress>>([.. Achievements.Where(a => ids.Contains(a.Id))])
            : Task.FromException<IReadOnlyList<AchievementProgress>>(MasteryFailure);
    }

    public List<Core.Collections.AchievementCategory> AchievementCategories { get; } = [];

    public List<Core.Collections.CollectionDefinition> AchievementDefinitions { get; } = [];

    public List<Core.Collections.AccountAchievementBits> AchievementBits { get; } = [];

    public Core.Collections.WorldMap World { get; set; } = CollectionTestData.World();

    /// <summary>When set, every collection call fails with it.</summary>
    public Exception? CollectionFailure { get; set; }

    public int WorldMapRequests { get; private set; }

    public List<IReadOnlyCollection<int>> AchievementBitRequests { get; } = [];

    public Task<IReadOnlyList<Core.Collections.AchievementCategory>> GetAchievementCategoriesAsync(CancellationToken cancellationToken = default) =>
        CollectionFailure is null
            ? Task.FromResult<IReadOnlyList<Core.Collections.AchievementCategory>>([.. AchievementCategories])
            : Task.FromException<IReadOnlyList<Core.Collections.AchievementCategory>>(CollectionFailure);

    public Task<IReadOnlyList<Core.Collections.CollectionDefinition>> GetAchievementsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default) =>
        CollectionFailure is null
            ? Task.FromResult<IReadOnlyList<Core.Collections.CollectionDefinition>>([.. AchievementDefinitions.Where(d => ids.Contains(d.AchievementId))])
            : Task.FromException<IReadOnlyList<Core.Collections.CollectionDefinition>>(CollectionFailure);

    public Task<IReadOnlyList<Core.Collections.AccountAchievementBits>> GetAccountAchievementBitsAsync(string apiKey, IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        AchievementBitRequests.Add(ids);
        return CollectionFailure is null
            ? Task.FromResult<IReadOnlyList<Core.Collections.AccountAchievementBits>>([.. AchievementBits.Where(a => ids.Contains(a.Id))])
            : Task.FromException<IReadOnlyList<Core.Collections.AccountAchievementBits>>(CollectionFailure);
    }

    public Task<Core.Collections.WorldMap> GetWorldMapAsync(CancellationToken cancellationToken = default)
    {
        WorldMapRequests++;
        return CollectionFailure is null ? Task.FromResult(World) : Task.FromException<Core.Collections.WorldMap>(CollectionFailure);
    }
}

internal sealed class FakeMasteryDefinitionStore : IMasteryDefinitionStore
{
    public List<MasteryDefinition> Stored { get; set; } = [];

    public DateTimeOffset? FetchedUtc { get; set; }

    public Task<IReadOnlyList<MasteryDefinition>> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MasteryDefinition>>([.. Stored]);

    public Task<DateTimeOffset?> GetFetchedUtcAsync(CancellationToken cancellationToken = default) => Task.FromResult(FetchedUtc);

    public Task SaveAsync(IReadOnlyCollection<MasteryDefinition> definitions, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default)
    {
        Stored = [.. definitions];
        FetchedUtc = fetchedUtc;
        return Task.CompletedTask;
    }
}

internal sealed class FakeMasteryProgressStore : IMasteryProgressStore
{
    public MasteryAccountProgress? Saved { get; set; }

    public MasterySyncStatus Status { get; set; } = MasterySyncStatus.Initial;

    public Exception? SaveFailure { get; set; }

    public Task<MasteryAccountProgress?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Saved);

    public Task SaveAsync(MasteryAccountProgress progress, CancellationToken cancellationToken = default)
    {
        if (SaveFailure is not null)
        {
            return Task.FromException(SaveFailure);
        }

        Saved = progress;
        return Task.CompletedTask;
    }

    public Task<MasterySyncStatus> LoadStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(Status);

    public Task SaveStatusAsync(MasterySyncStatus status, CancellationToken cancellationToken = default)
    {
        Status = status;
        return Task.CompletedTask;
    }
}

internal sealed class FakeSettingsStore : ISettingsStore
{
    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(new AppSettings());

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

internal sealed class StubHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

    public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

    public List<HttpRequestMessage> Requests { get; } = [];

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_respond(request));
    }
}

internal sealed class ThrowingHandler : HttpMessageHandler
{
    private readonly Exception _exception;

    public ThrowingHandler(Exception exception) => _exception = exception;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(_exception);
}

internal sealed class FakeItemInfoStore : IItemInfoStore
{
    public Dictionary<int, ItemInfo> Items { get; } = [];

    public int SaveCalls { get; private set; }

    public Task<IReadOnlyDictionary<int, ItemInfo>> GetAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<int, ItemInfo>>(ids.Where(Items.ContainsKey).ToDictionary(id => id, id => Items[id]));

    public Task SaveAsync(IReadOnlyCollection<ItemInfo> items, CancellationToken cancellationToken = default)
    {
        SaveCalls++;
        foreach (var item in items)
        {
            Items[item.Id] = item;
        }

        return Task.CompletedTask;
    }
}

internal sealed class FakeRecipeStore : IRecipeStore
{
    public Dictionary<int, Recipe> Recipes { get; } = [];

    public Task<IReadOnlySet<int>> GetKnownIdsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<int>>(Recipes.Keys.ToHashSet());

    public Task SaveAsync(IReadOnlyCollection<Recipe> recipes, CancellationToken cancellationToken = default)
    {
        foreach (var recipe in recipes)
        {
            Recipes[recipe.Id] = recipe;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Recipe>> LoadAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Recipe>>([.. Recipes.Values]);
}

internal sealed class FakeGoalStore : IGoalStore
{
    public IReadOnlyList<Goal> Saved { get; set; } = [];

    public int SaveCount { get; private set; }

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<Goal>> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Saved);

    public Task SaveAsync(IReadOnlyList<Goal> goals, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        Saved = goals;
        SaveCount++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeLegendaryStore : ILegendaryStore
{
    public List<int> Ids { get; } = [];

    public DateTimeOffset? FetchedUtc { get; set; }

    public Task<IReadOnlyList<int>> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<int>>([.. Ids]);

    public Task<DateTimeOffset?> GetFetchedUtcAsync(CancellationToken cancellationToken = default) => Task.FromResult(FetchedUtc);

    public Task SaveAsync(IReadOnlyCollection<int> itemIds, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default)
    {
        Ids.Clear();
        Ids.AddRange(itemIds);
        FetchedUtc = fetchedUtc;
        return Task.CompletedTask;
    }
}

/// <summary>A clock the test moves by hand.</summary>
internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now;

    public ManualTime(DateTimeOffset? start = null) => _now = start ?? new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal sealed class FakeForgeApiClient : IForgeApiClient
{
    public Dictionary<int, List<ForgeRecipe>> Recipes { get; } = [];

    public List<int> Requests { get; } = [];

    public string? LastKey { get; private set; }

    /// <summary>Thrown for every request, or only for the given item when <see cref="FailOnItem"/> is set.</summary>
    public Exception? Failure { get; set; }

    public int? FailOnItem { get; set; }

    public Task<IReadOnlyList<ForgeRecipe>> GetRecipesAsync(int itemId, string apiKey, CancellationToken cancellationToken = default)
    {
        Requests.Add(itemId);
        LastKey = apiKey;
        if (Failure is not null && (FailOnItem is null || FailOnItem == itemId))
        {
            return Task.FromException<IReadOnlyList<ForgeRecipe>>(Failure);
        }

        return Task.FromResult<IReadOnlyList<ForgeRecipe>>([.. Recipes.GetValueOrDefault(itemId) ?? []]);
    }
}

internal sealed class FakeForgeRecipeStore : IForgeRecipeStore
{
    private readonly Dictionary<int, DateTimeOffset> _lookups = [];
    private readonly Dictionary<int, List<(Recipe Recipe, bool Verified)>> _recipes = [];
    private int _next = 1;

    public Task<DateTimeOffset?> GetFetchedUtcAsync(int itemId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_lookups.TryGetValue(itemId, out var at) ? (DateTimeOffset?)at : null);

    public Task SaveAsync(int itemId, IReadOnlyList<ForgeRecipeDraft> recipes, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default)
    {
        _lookups[itemId] = fetchedUtc;
        _recipes[itemId] = [.. recipes.Select(r => (new Recipe(-(IForgeRecipeStore.IdBase + _next++), itemId, r.OutputCount, r.Ingredients, [], RecipeSource.Local, Kind: RecipeKind.MysticForge), r.IsVerified))];
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Recipe>> GetRecipesForAsync(int itemId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Recipe>>([.. _recipes.GetValueOrDefault(itemId)?.Select(r => r.Recipe) ?? []]);

    public Task<ForgeRecipeSet> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        var all = _recipes.Values.SelectMany(x => x).ToList();
        return Task.FromResult(new ForgeRecipeSet([.. all.Select(r => r.Recipe)], all.Where(r => !r.Verified).Select(r => r.Recipe.Id).ToHashSet()));
    }

    public bool HasLookup(int itemId) => _lookups.ContainsKey(itemId);

    public IReadOnlyList<(Recipe Recipe, bool Verified)> Stored(int itemId) => _recipes.GetValueOrDefault(itemId) ?? [];
}

internal sealed class FakePriceStore : IPriceStore
{
    public Dictionary<int, PriceLookup> Lookups { get; } = [];

    public int SaveCalls { get; private set; }

    public Task<IReadOnlyDictionary<int, PriceLookup>> GetAsync(IReadOnlyCollection<int> itemIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<int, PriceLookup>>(itemIds.Where(Lookups.ContainsKey).ToDictionary(id => id, id => Lookups[id]));

    public Task SaveAsync(IReadOnlyCollection<PriceLookup> lookups, CancellationToken cancellationToken = default)
    {
        SaveCalls++;
        foreach (var lookup in lookups)
        {
            Lookups[lookup.ItemId] = lookup;
        }

        return Task.CompletedTask;
    }
}

internal sealed class FakeAcquisitionStore : IAcquisitionStore
{
    public IReadOnlyList<AcquisitionOffer> Saved { get; set; } = [];

    public int SaveCount { get; private set; }

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<AcquisitionOffer>> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Saved);

    public Task SaveAsync(IReadOnlyList<AcquisitionOffer> offers, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        Saved = offers;
        SaveCount++;
        return Task.CompletedTask;
    }
}
