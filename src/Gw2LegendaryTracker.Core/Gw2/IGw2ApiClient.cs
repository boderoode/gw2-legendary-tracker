using Gw2LegendaryTracker.Core.Crafting;
using Gw2LegendaryTracker.Core.Items;
using Gw2LegendaryTracker.Core.Masteries;
using Gw2LegendaryTracker.Core.Trading;

namespace Gw2LegendaryTracker.Core.Gw2;

/// <summary>Read-only access to the official Guild Wars 2 API. Implementations throw <see cref="Gw2ApiException"/> on failure.</summary>
public interface IGw2ApiClient
{
    Task<Gw2TokenInfo> GetTokenInfoAsync(string apiKey, CancellationToken cancellationToken = default);

    Task<AccountSnapshot> GetAccountSnapshotAsync(string apiKey, DateTimeOffset capturedUtc, CancellationToken cancellationToken = default);

    /// <summary>Public item data (no API key needed). At most 200 ids per call; unknown ids are left out of the result.</summary>
    Task<IReadOnlyList<ItemInfo>> GetItemsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Ids of all recipes in the game (public, no key needed).</summary>
    Task<IReadOnlyList<int>> GetRecipeIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>Recipes by id (public). At most 200 ids per call. Malformed recipes are left out.</summary>
    Task<IReadOnlyList<Recipe>> GetRecipesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Item ids of every Legendary in the game (public, no key needed).</summary>
    Task<IReadOnlyList<int>> GetLegendaryItemIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>Item ids of all raw crafting materials (public). These are bought or gathered, never forged.</summary>
    Task<IReadOnlyList<int>> GetMaterialItemIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>Names of wallet currencies by id (public). Unknown ids are left out of the result.</summary>
    Task<IReadOnlyDictionary<int, string>> GetCurrencyNamesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Trading Post prices (public, no key needed). At most 200 ids per call; items that are not on the
    /// Trading Post are left out of the result.
    /// </summary>
    Task<IReadOnlyList<TradingPostPrice>> GetTradingPostPricesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>The names of all wallet currencies (public), e.g. to pick one in a form.</summary>
    Task<IReadOnlyDictionary<int, string>> GetAllCurrencyNamesAsync(CancellationToken cancellationToken = default);

    /// <summary>All mastery tracks with their levels (public, no key needed). Malformed tracks are left out.</summary>
    Task<IReadOnlyList<MasteryDefinition>> GetMasteriesAsync(CancellationToken cancellationToken = default);

    /// <summary>The mastery tracks the account has trained in. Needs the "progression" permission.</summary>
    Task<IReadOnlyList<AccountMastery>> GetAccountMasteriesAsync(string apiKey, CancellationToken cancellationToken = default);

    /// <summary>Mastery points per region and the unlocked mastery tracks. Needs the "progression" permission.</summary>
    Task<AccountMasteryPoints> GetAccountMasteryPointsAsync(string apiKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Progress on the given achievements. Needs the "progression" permission. Achievements the account has
    /// no progress on are left out of the result.
    /// </summary>
    Task<IReadOnlyList<AchievementProgress>> GetAccountAchievementsAsync(string apiKey, IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>All achievement categories with the ids of their achievements (public).</summary>
    Task<IReadOnlyList<Collections.AchievementCategory>> GetAchievementCategoriesAsync(CancellationToken cancellationToken = default);

    /// <summary>Achievements with their bits (public). Unknown ids and malformed achievements are left out.</summary>
    Task<IReadOnlyList<Collections.CollectionDefinition>> GetAchievementsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Which bits (steps) of the given achievements the account has done. Needs the "progression" permission.
    /// Achievements without progress are left out.
    /// </summary>
    Task<IReadOnlyList<Collections.AccountAchievementBits>> GetAccountAchievementBitsAsync(string apiKey, IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>The maps of Tyria (continent 1, floor 1) with their rectangles and named places (public).</summary>
    Task<Collections.WorldMap> GetWorldMapAsync(CancellationToken cancellationToken = default);
}
