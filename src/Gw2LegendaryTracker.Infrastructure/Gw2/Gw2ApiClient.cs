using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Globalization;
using System.Text.Json.Serialization;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Core.Cosmetics;
using Gw2LegendaryTracker.Core.Crafting;
using Gw2LegendaryTracker.Core.Gw2;
using Gw2LegendaryTracker.Core.Items;
using Gw2LegendaryTracker.Core.Masteries;
using Gw2LegendaryTracker.Core.Trading;

namespace Gw2LegendaryTracker.Infrastructure.Gw2;

/// <summary>Read-only client for the official API. The key is sent only in the Authorization header, never in URLs or messages.</summary>
public sealed class Gw2ApiClient : IGw2ApiClient, ICosmeticsApiClient
{
    private const int MaxItemsPerRequest = 200;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;

    public Gw2ApiClient(HttpClient http) => _http = http;

    public async Task<WeaponLoadout?> GetEquippedWeaponsAsync(string apiKey, string character, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(character);
        if (character.Length > 64 || character is "." or ".." || character.Contains('/') || character.Contains('\\')) return null;
        var uri = $"v2/characters/{Uri.EscapeDataString(character)}/equipmenttabs/active";
        var tab = await GetAsync<JsonElement>(uri, apiKey, token).ConfigureAwait(false);
        if (tab.ValueKind == JsonValueKind.Array && tab.GetArrayLength() == 1) tab = tab[0];
        static JsonElement Field(JsonElement o, string key) =>
            o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out var value) ? value : default;
        static int Id(JsonElement item) => Field(item, "id") is { ValueKind: JsonValueKind.Number } number &&
            number.TryGetInt32(out var id) && id > 0 ? id : 0;
        if (Field(tab, "is_active").ValueKind != JsonValueKind.True ||
            Field(tab, "equipment") is not { ValueKind: JsonValueKind.Array } gear) return null;
        var slots = new Dictionary<string, int>();
        foreach (var item in gear.EnumerateArray())
        {
            var name = Field(item, "slot").ToString();
            if (name is not ("WeaponA1" or "WeaponA2" or "WeaponB1" or "WeaponB2")) continue;
            if (Id(item) == 0 || !slots.TryAdd(name, Id(item))) return null;
        }
        if (slots.Count == 0) return null;
        var ids = slots.Values.Distinct().Order().ToArray();
        var items = await GetAsync<JsonElement>($"v2/items?ids={string.Join(',', ids)}&lang=en", null, token).ConfigureAwait(false);
        if (items.ValueKind != JsonValueKind.Array) return null;
        var types = new Dictionary<int, string>();
        foreach (var item in items.EnumerateArray())
        {
            if (Field(item, "type").ToString() != "Weapon") continue;
            var type = Field(Field(item, "details"), "type").ToString() switch
            {
                "Harpoon" => "Spear", "LongBow" => "Longbow", "ShortBow" => "Shortbow", var other => other
            };
            if (WeaponIndex.IsWeapon(type)) types[Id(item)] = type;
        }
        if (!ids.All(types.ContainsKey)) return null;
        string? Read(string slot) => types.GetValueOrDefault(slots.GetValueOrDefault(slot));
        return WeaponLoadout.FromSlots(Read("WeaponA1"), Read("WeaponA2"), Read("WeaponB1"), Read("WeaponB2"));
    }

    public async Task<EquippedBuild?> GetEquippedBuildAsync(string apiKey, string character, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(character);
        if (character.Length > 64 || character is "." or ".." || character.Contains('/') || character.Contains('\\')) return null;
        var uri = $"v2/characters/{Uri.EscapeDataString(character)}/buildtabs/active";
        var data = await GetAsync<JsonElement>(uri, apiKey, token).ConfigureAwait(false);
        if (data.ValueKind == JsonValueKind.Array && data.GetArrayLength() == 1) data = data[0];
        static JsonElement Field(JsonElement item, string key) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) ? value : default;
        static int Number(JsonElement item) => item.ValueKind == JsonValueKind.Number &&
            item.TryGetInt32(out var id) && id > 0 ? id : 0;
        if (Field(data, "is_active").ValueKind != JsonValueKind.True) return null;
        var build = Field(data, "build");
        var profession = Field(build, "profession");
        var specs = Field(build, "specializations");
        var skills = Field(build, "skills");
        var utilities = Field(skills, "utilities");
        if (profession.ValueKind != JsonValueKind.String || specs.ValueKind != JsonValueKind.Array ||
            specs.GetArrayLength() != 3 || utilities.ValueKind != JsonValueKind.Array || utilities.GetArrayLength() != 3) return null;
        var traits = specs.EnumerateArray().Select(s => Field(s, "traits")).Where(t => t.ValueKind == JsonValueKind.Array)
            .SelectMany(t => t.EnumerateArray().Select(Number)).Where(id => id > 0).Take(9).ToArray();
        return new(profession.GetString()!, Number(Field(specs[2], "id")), Number(Field(skills, "heal")),
            utilities.EnumerateArray().Select(Number).ToArray(), Number(Field(skills, "elite")), traits);
    }

    public async Task<Gw2TokenInfo> GetTokenInfoAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        var dto = await GetAsync<TokenInfoDto>("v2/tokeninfo", apiKey, cancellationToken).ConfigureAwait(false);
        return new Gw2TokenInfo(dto.Id ?? string.Empty, dto.Name ?? string.Empty, dto.Permissions ?? []);
    }

    public async Task<AccountSnapshot> GetAccountSnapshotAsync(string apiKey, DateTimeOffset capturedUtc, CancellationToken cancellationToken = default)
    {
        var account = await GetAsync<AccountDto>("v2/account", apiKey, cancellationToken).ConfigureAwait(false);
        var bank = await GetAsync<List<StackDto?>>("v2/account/bank", apiKey, cancellationToken).ConfigureAwait(false);
        var materials = await GetAsync<List<StackDto?>>("v2/account/materials", apiKey, cancellationToken).ConfigureAwait(false);
        var shared = await GetAsync<List<StackDto?>>("v2/account/inventory", apiKey, cancellationToken).ConfigureAwait(false);
        var wallet = await GetAsync<List<WalletDto>>("v2/account/wallet", apiKey, cancellationToken).ConfigureAwait(false);
        var characters = await GetAsync<List<CharacterDto>>("v2/characters?ids=all", apiKey, cancellationToken).ConfigureAwait(false);

        var items = new List<InventoryEntry>();
        items.AddRange(ToEntries(bank, InventorySource.Bank));
        items.AddRange(ToEntries(materials, InventorySource.Materials));
        items.AddRange(ToEntries(shared, InventorySource.SharedInventory));
        foreach (var character in characters)
        {
            var slots = (character.Bags ?? []).Where(bag => bag is not null).SelectMany(bag => bag!.Inventory ?? []);
            items.AddRange(ToEntries(slots, InventorySource.Character, character.Name ?? string.Empty));
        }

        return new AccountSnapshot(
            account.Name ?? string.Empty,
            capturedUtc,
            items,
            wallet.Select(w => new WalletEntry(w.Id, w.Value)).ToList())
        {
            PersonalFractalLevel = account.FractalLevel,
        };
    }

    public async Task<IReadOnlyList<ItemInfo>> GetItemsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        if (ids.Count > MaxItemsPerRequest)
        {
            throw new ArgumentException($"At most {MaxItemsPerRequest} ids per request.", nameof(ids));
        }

        var query = string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

        // The API answers 404 when none of the ids exist and 206 when only some do; both are normal for us.
        var items = await GetAsync<List<ItemDto>>($"v2/items?ids={query}&lang=en", apiKey: null, cancellationToken, notFoundIsEmpty: true).ConfigureAwait(false);
        return (items ?? [])
            .Where(i => !string.IsNullOrWhiteSpace(i.Name))
            .Select(i => new ItemInfo(i.Id, i.Name!, i.Icon, i.Rarity ?? "Basic", i.Description))
            .ToList();
    }

    public async Task<IReadOnlyList<TradingPostPrice>> GetTradingPostPricesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        if (ids.Count > MaxItemsPerRequest)
        {
            throw new ArgumentException($"At most {MaxItemsPerRequest} ids per request.", nameof(ids));
        }

        var query = string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

        // 206 means some ids are not on the Trading Post; 404 means none are. Both are normal.
        var prices = await GetAsync<List<PriceDto>>($"v2/commerce/prices?ids={query}", apiKey: null, cancellationToken, notFoundIsEmpty: true).ConfigureAwait(false);
        return [.. (prices ?? [])
            .Where(p => p.Id > 0)
            .Select(p => new TradingPostPrice(
                p.Id,
                p.Buys?.UnitPrice ?? 0,
                p.Buys?.Quantity ?? 0,
                p.Sells?.UnitPrice ?? 0,
                p.Sells?.Quantity ?? 0))];
    }

    public async Task<IReadOnlyDictionary<int, string>> GetAllCurrencyNamesAsync(CancellationToken cancellationToken = default)
    {
        var currencies = await GetAsync<List<CurrencyDto>>("v2/currencies?ids=all&lang=en", apiKey: null, cancellationToken).ConfigureAwait(false);
        return currencies
            .Where(c => !string.IsNullOrWhiteSpace(c.Name))
            .ToDictionary(c => c.Id, c => c.Name!);
    }

    public async Task<IReadOnlyDictionary<int, string>> GetCurrencyNamesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        var query = string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        var currencies = await GetAsync<List<CurrencyDto>>($"v2/currencies?ids={query}&lang=en", apiKey: null, cancellationToken, notFoundIsEmpty: true).ConfigureAwait(false);
        return (currencies ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Name))
            .ToDictionary(c => c.Id, c => c.Name!);
    }

    public async Task<IReadOnlyList<int>> GetMaterialItemIdsAsync(CancellationToken cancellationToken = default)
    {
        var categories = await GetAsync<List<MaterialCategoryDto>>("v2/materials?ids=all", apiKey: null, cancellationToken).ConfigureAwait(false);
        return [.. categories.SelectMany(c => c.Items ?? []).Distinct()];
    }

    public async Task<IReadOnlyList<int>> GetLegendaryItemIdsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<List<int>>("v2/legendaryarmory", apiKey: null, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<int>> GetRecipeIdsAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<List<int>>("v2/recipes", apiKey: null, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Recipe>> GetRecipesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        if (ids.Count > MaxItemsPerRequest)
        {
            throw new ArgumentException($"At most {MaxItemsPerRequest} ids per request.", nameof(ids));
        }

        var query = string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        var dtos = await GetAsync<List<RecipeDto>>($"v2/recipes?ids={query}", apiKey: null, cancellationToken, notFoundIsEmpty: true).ConfigureAwait(false);

        // A recipe we cannot interpret completely is dropped rather than planned with wrong numbers.
        return (dtos ?? [])
            .Where(r => r.OutputItemId > 0 && r.OutputItemCount > 0 && r.Ingredients is { Count: > 0 } && r.Ingredients.All(i => i.ItemId > 0 && i.Count > 0))
            .Select(r => new Recipe(
                r.Id,
                r.OutputItemId,
                r.OutputItemCount,
                [.. r.Ingredients!.Select(i => new Ingredient(MaterialKey.Item(i.ItemId), i.Count))],
                r.Disciplines ?? [],
                RecipeSource.Api,
                RequiresGuildUpgrades: r.GuildIngredients is { Count: > 0 }))
            .ToList();
    }

    public async Task<IReadOnlyList<MasteryDefinition>> GetMasteriesAsync(CancellationToken cancellationToken = default)
    {
        var dtos = await GetAsync<List<MasteryDto?>>("v2/masteries?ids=all&lang=en", apiKey: null, cancellationToken).ConfigureAwait(false);

        // A track we cannot read completely is dropped: a plan could otherwise be checked against wrong levels.
        return [.. dtos
            .Where(d => d is { Id: > 0, Levels.Count: > 0 } && !string.IsNullOrWhiteSpace(d.Name) && !string.IsNullOrWhiteSpace(d.Region)
                && d.Levels.All(l => l is { PointCost: >= 0, ExpCost: >= 0 }))
            .Select(d => new MasteryDefinition(
                d!.Id,
                d.Name!,
                d.Region!,
                d.Order,
                [.. d.Levels!.Select(l => new MasteryLevelDefinition(l!.Name ?? string.Empty, l.PointCost, l.ExpCost))]))];
    }

    public async Task<IReadOnlyList<AccountMastery>> GetAccountMasteriesAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        var dtos = await GetAsync<List<AccountMasteryDto?>>("v2/account/masteries", apiKey, cancellationToken).ConfigureAwait(false);
        return [.. dtos.Where(d => d is { Id: > 0, Level: >= 0 }).Select(d => new AccountMastery(d!.Id, d.Level))];
    }

    public async Task<AccountMasteryPoints> GetAccountMasteryPointsAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        var dto = await GetAsync<MasteryPointsDto>("v2/account/mastery/points", apiKey, cancellationToken).ConfigureAwait(false);
        return new AccountMasteryPoints(
            [.. (dto.Totals ?? [])
                .Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Region))
                .Select(t => new RegionPoints(t!.Region!, Math.Max(0, t.Spent), Math.Max(0, t.Earned)))],
            [.. (dto.Unlocked ?? []).Where(id => id > 0).Distinct()]);
    }

    public async Task<IReadOnlyList<AchievementProgress>> GetAccountAchievementsAsync(string apiKey, IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentNullException.ThrowIfNull(ids);

        var result = new List<AchievementProgress>();
        foreach (var chunk in ids.Where(id => id > 0).Distinct().Chunk(MaxItemsPerRequest))
        {
            var query = string.Join(',', chunk.Select(id => id.ToString(CultureInfo.InvariantCulture)));

            // The API answers 404 when the account has progress on none of the ids, 206 when only on some.
            var dtos = await GetAsync<List<AchievementDto?>>($"v2/account/achievements?ids={query}", apiKey, cancellationToken, notFoundIsEmpty: true).ConfigureAwait(false);
            result.AddRange((dtos ?? [])
                .Where(d => d is { Id: > 0 })
                .Select(d => new AchievementProgress(d!.Id, d.Done, Math.Max(0, d.Current ?? 0), Math.Max(0, d.Max ?? 0))));
        }

        return result;
    }

    public async Task<IReadOnlyList<AchievementCategory>> GetAchievementCategoriesAsync(CancellationToken cancellationToken = default)
    {
        var dtos = await GetAsync<List<CategoryDto?>>("v2/achievements/categories?ids=all&lang=en", apiKey: null, cancellationToken).ConfigureAwait(false);
        return [.. dtos
            .Where(d => d is { Id: > 0 } && !string.IsNullOrWhiteSpace(d.Name))
            .Select(d => new AchievementCategory(d!.Id, d.Name!.Trim(), [.. (d.Achievements ?? []).Select(AchievementIdOf).Where(id => id > 0).Distinct()]))];
    }

    public async Task<IReadOnlyList<CollectionDefinition>> GetAchievementsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<CollectionDefinition>();
        foreach (var chunk in ids.Where(id => id > 0).Distinct().Chunk(MaxItemsPerRequest))
        {
            var query = string.Join(',', chunk.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            var dtos = await GetAsync<List<AchievementDefinitionDto?>>($"v2/achievements?ids={query}&lang=en", apiKey: null, cancellationToken, notFoundIsEmpty: true).ConfigureAwait(false);
            result.AddRange((dtos ?? [])
                .Where(d => d is { Id: > 0 } && !string.IsNullOrWhiteSpace(d.Name))
                .Select(d => new CollectionDefinition(
                    d!.Id,
                    d.Name!.Trim(),
                    d.Description ?? string.Empty,
                    d.Flags?.Contains("Hidden", StringComparer.Ordinal) == true,
                    // The bit index is the position in the list, the number /v2/account/achievements reports.
                    [.. (d.Bits ?? []).Select((b, i) => new CollectionBit(
                        i,
                        b is { Id: > 0 } && b.Type is "Item" ? b.Id : null,
                        string.IsNullOrWhiteSpace(b?.Text) ? null : b.Text))])));
        }

        return result;
    }

    public async Task<IReadOnlyList<AccountAchievementBits>> GetAccountAchievementBitsAsync(string apiKey, IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentNullException.ThrowIfNull(ids);

        var result = new List<AccountAchievementBits>();
        foreach (var chunk in ids.Where(id => id > 0).Distinct().Chunk(MaxItemsPerRequest))
        {
            var query = string.Join(',', chunk.Select(id => id.ToString(CultureInfo.InvariantCulture)));

            // As for the mastery achievements: 404 when the account has progress on none of the ids.
            var dtos = await GetAsync<List<AchievementDto?>>($"v2/account/achievements?ids={query}", apiKey, cancellationToken, notFoundIsEmpty: true).ConfigureAwait(false);
            result.AddRange((dtos ?? [])
                .Where(d => d is { Id: > 0 })
                .Select(d => new AccountAchievementBits(d!.Id, d.Done, [.. (d.Bits ?? []).Where(b => b >= 0).Distinct().Order()])));
        }

        return result;
    }

    public async Task<WorldMap> GetWorldMapAsync(CancellationToken cancellationToken = default)
    {
        var floor = await GetAsync<FloorDto>("v2/continents/1/floors/1?lang=en", apiKey: null, cancellationToken).ConfigureAwait(false);
        var maps = new List<MapArea>();
        var places = new List<MapPlace>();
        foreach (var region in (floor.Regions ?? []).Values.OfType<RegionDto>())
        {
            foreach (var (key, map) in region.Maps ?? [])
            {
                if (map is null || !int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var mapId) || mapId <= 0
                    || string.IsNullOrWhiteSpace(map.Name) || Rect(map.ContinentRect) is not { } c)
                {
                    continue;
                }

                var inner = Rect(map.MapRect) is { } m ? new MapRect(m.X0, m.Y0, m.X1, m.Y1) : null;
                maps.Add(new MapArea(mapId, map.Name.Trim(), c.X0, c.Y0, c.X1, c.Y1, inner));

                foreach (var poi in (map.PointsOfInterest ?? []).Values.OfType<PoiDto>())
                {
                    if (!string.IsNullOrWhiteSpace(poi.Name) && Point(poi.Coord) is { } p && KindOf(poi.Type) is { } kind)
                    {
                        places.Add(new MapPlace(poi.Name.Trim(), kind, mapId, p.X, p.Y, string.IsNullOrWhiteSpace(poi.ChatLink) ? null : poi.ChatLink));
                    }
                }

                foreach (var sector in (map.Sectors ?? []).Values.OfType<SectorDto>())
                {
                    if (!string.IsNullOrWhiteSpace(sector.Name) && Point(sector.Coord) is { } p)
                    {
                        places.Add(new MapPlace(sector.Name.Trim(), PlaceKind.Sector, mapId, p.X, p.Y, null));
                    }
                }

                foreach (var task in (map.Tasks ?? []).Values.OfType<TaskDto>())
                {
                    if (!string.IsNullOrWhiteSpace(task.Objective) && Point(task.Coord) is { } p)
                    {
                        places.Add(new MapPlace(task.Objective.Trim().TrimEnd('.'), PlaceKind.Heart, mapId, p.X, p.Y, null));
                    }
                }
            }
        }

        if (maps.Count == 0)
        {
            throw new Gw2ApiException(Gw2ApiErrorKind.Unexpected, "De kaartgegevens van de Guild Wars 2-servers waren leeg.");
        }

        return new WorldMap(maps, places);
    }

    private static PlaceKind? KindOf(string? type) => type switch
    {
        "waypoint" => PlaceKind.Waypoint,
        "landmark" => PlaceKind.Landmark,
        "vista" => PlaceKind.Vista,
        "unlock" => PlaceKind.Unlock,
        _ => null,
    };

    private static (double X, double Y)? Point(List<double>? coord) =>
        coord is { Count: >= 2 } && double.IsFinite(coord[0]) && double.IsFinite(coord[1]) ? (coord[0], coord[1]) : null;

    private static (double X0, double Y0, double X1, double Y1)? Rect(List<List<double>?>? rect) =>
        rect is { Count: 2 } && Point(rect[0]) is { } a && Point(rect[1]) is { } b && b.X > a.X && b.Y > a.Y ? (a.X, a.Y, b.X, b.Y) : null;

    /// <summary>Categories list achievement ids as numbers, or (in newer schemas) as objects with an id.</summary>
    private static int AchievementIdOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number when element.TryGetInt32(out var id) => id,
        JsonValueKind.Object when element.TryGetProperty("id", out var id) && id.TryGetInt32(out var value) => value,
        _ => 0,
    };

    public async Task<IReadOnlyList<CosmeticSkin>> GetAllSkinsAsync(IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var ids = await GetAsync<List<int>>("v2/skins", apiKey: null, cancellationToken).ConfigureAwait(false);
        var skins = new List<CosmeticSkin>(ids.Count);
        foreach (var chunk in ids.Chunk(MaxItemsPerRequest))
        {
            var query = string.Join(',', chunk.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            var dtos = await GetAsync<List<SkinDto>>($"v2/skins?ids={query}&lang=en", apiKey: null, cancellationToken, notFoundIsEmpty: true).ConfigureAwait(false);
            skins.AddRange((dtos ?? []).Select(ToSkin).OfType<CosmeticSkin>());
            progress?.Report(skins.Count);
        }

        return skins;
    }

    public async Task<IReadOnlyList<DyeColor>> GetAllDyeColorsAsync(CancellationToken cancellationToken = default)
    {
        var dtos = await GetAsync<List<ColorDto>>("v2/colors?ids=all&lang=en", apiKey: null, cancellationToken).ConfigureAwait(false);
        return [.. dtos.Select(ToColor).OfType<DyeColor>()];
    }

    public async Task<IReadOnlySet<int>> GetUnlockedSkinIdsAsync(string apiKey, CancellationToken cancellationToken = default) =>
        (await GetAsync<List<int>>("v2/account/skins", apiKey, cancellationToken).ConfigureAwait(false)).ToHashSet();

    public async Task<IReadOnlySet<int>> GetUnlockedDyeIdsAsync(string apiKey, CancellationToken cancellationToken = default) =>
        (await GetAsync<List<int>>("v2/account/dyes", apiKey, cancellationToken).ConfigureAwait(false)).ToHashSet();

    public async Task<IReadOnlyList<string>> GetCharacterNamesAsync(string apiKey, CancellationToken cancellationToken = default) =>
        await GetAsync<List<string>>("v2/characters", apiKey, cancellationToken).ConfigureAwait(false);

    public async Task<CharacterLook> GetCharacterLookAsync(string apiKey, string characterName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(characterName);

        var name = Uri.EscapeDataString(characterName);
        var core = await GetAsync<CharacterCoreDto>($"v2/characters/{name}/core", apiKey, cancellationToken).ConfigureAwait(false);
        var equipment = await GetAsync<EquipmentDto>($"v2/characters/{name}/equipment", apiKey, cancellationToken).ConfigureAwait(false);

        var slots = new Dictionary<LookSlot, SlotLook>();
        foreach (var piece in equipment.Equipment ?? [])
        {
            if (piece.Slot is null || CharacterOptions.SlotOfEquipment(piece.Slot) is not { } slot)
            {
                continue;
            }

            // Without a skin the item shows its own default skin, which this endpoint does not name.
            if (piece.Skin is not { } skinId)
            {
                continue;
            }

            var dyes = piece.Dyes ?? [];
            slots[slot] = new SlotLook(
                skinId,
                dyes.ElementAtOrDefault(0),
                dyes.ElementAtOrDefault(1),
                dyes.ElementAtOrDefault(2),
                dyes.ElementAtOrDefault(3));
        }

        return new CharacterLook(core.Race ?? CharacterOptions.Races[0], core.Gender ?? CharacterOptions.Genders[0], core.Profession ?? CharacterOptions.Professions[0], slots);
    }

    private static CosmeticSkin? ToSkin(SkinDto dto)
    {
        var category = dto.Type switch
        {
            "Armor" => SkinCategory.Armor,
            "Weapon" => SkinCategory.Weapon,
            "Back" => SkinCategory.Back,
            "Gathering" => SkinCategory.Gathering,
            _ => (SkinCategory?)null,
        };

        if (category is null || string.IsNullOrWhiteSpace(dto.Name))
        {
            return null;
        }

        var slot = category == SkinCategory.Back ? "Back" : dto.Details?.Type;
        if (string.IsNullOrWhiteSpace(slot))
        {
            return null;
        }

        var dyeSlots = dto.Details?.DyeSlots?.Default?.Count(entry => entry.ValueKind == JsonValueKind.Object) ?? 0;
        return new CosmeticSkin(
            dto.Id,
            dto.Name,
            dto.Icon,
            category.Value,
            slot,
            dto.Details?.WeightClass,
            dto.Rarity ?? "Basic",
            dto.Restrictions ?? [],
            dyeSlots,
            dto.Description);
    }

    private static DyeColor? ToColor(ColorDto dto)
    {
        var rgb = dto.Cloth?.Rgb is { Count: 3 } cloth ? cloth : dto.BaseRgb;
        if (string.IsNullOrWhiteSpace(dto.Name) || rgb is not { Count: 3 })
        {
            return null;
        }

        var categories = dto.Categories ?? [];
        return new DyeColor(
            dto.Id,
            dto.Name,
            Math.Clamp(rgb[0], 0, 255),
            Math.Clamp(rgb[1], 0, 255),
            Math.Clamp(rgb[2], 0, 255),
            categories.ElementAtOrDefault(0),
            categories.ElementAtOrDefault(1),
            categories.ElementAtOrDefault(2));
    }

    private static IEnumerable<InventoryEntry> ToEntries(IEnumerable<StackDto?> stacks, InventorySource source, string character = "") =>
        stacks.Where(s => s is { Count: > 0 }).Select(s => new InventoryEntry(s!.Id, s.Count, source, character));

    private async Task<T> GetAsync<T>(string path, string? apiKey, CancellationToken cancellationToken, bool notFoundIsEmpty = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (apiKey is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new Gw2ApiException(Gw2ApiErrorKind.Offline, "Geen verbinding met de Guild Wars 2-servers. Controleer je internetverbinding.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new Gw2ApiException(Gw2ApiErrorKind.Offline, "De Guild Wars 2-servers reageren niet. Probeer het later opnieuw.", ex);
        }

        using (response)
        {
            if (notFoundIsEmpty && response.StatusCode == HttpStatusCode.NotFound)
            {
                return default!;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw await ToExceptionAsync(response, cancellationToken).ConfigureAwait(false);
            }

            try
            {
                return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken).ConfigureAwait(false)
                    ?? throw new Gw2ApiException(Gw2ApiErrorKind.Unexpected, "De Guild Wars 2-servers gaven een leeg antwoord.");
            }
            catch (JsonException ex)
            {
                throw new Gw2ApiException(Gw2ApiErrorKind.Unexpected, "De Guild Wars 2-servers gaven een onverwacht antwoord.", ex);
            }
        }
    }

    private static async Task<Gw2ApiException> ToExceptionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await ReadErrorTextAsync(response, cancellationToken).ConfigureAwait(false);

        return response.StatusCode switch
        {
            // The API reports "requires scope X" when a valid key lacks a permission.
            HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest
                when text.Contains("scope", StringComparison.OrdinalIgnoreCase) =>
                new Gw2ApiException(Gw2ApiErrorKind.MissingPermissions, "De API-key mist een benodigd recht. Maak een nieuwe key met alle gevraagde rechten."),
            HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest =>
                new Gw2ApiException(Gw2ApiErrorKind.InvalidKey, "De API-key is ongeldig of ingetrokken. Maak een nieuwe key aan."),
            HttpStatusCode.TooManyRequests =>
                new Gw2ApiException(Gw2ApiErrorKind.RateLimited, "Te veel verzoeken aan de Guild Wars 2-servers. Wacht een minuut en probeer het opnieuw."),
            >= HttpStatusCode.InternalServerError =>
                new Gw2ApiException(Gw2ApiErrorKind.ServerError, "De Guild Wars 2-servers hebben een storing. Probeer het later opnieuw."),
            _ => new Gw2ApiException(Gw2ApiErrorKind.Unexpected, $"Onverwachte fout van de Guild Wars 2-servers (HTTP {(int)response.StatusCode})."),
        };
    }

    private static async Task<string> ReadErrorTextAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ErrorDto>(JsonOptions, cancellationToken).ConfigureAwait(false);
            return error?.Text ?? string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private sealed record TokenInfoDto(string? Id, string? Name, List<string>? Permissions);

    private sealed record ItemDto(int Id, string? Name, string? Icon, string? Rarity, string? Description);

    private sealed record RecipeDto(
        int Id,
        [property: JsonPropertyName("output_item_id")] int OutputItemId,
        [property: JsonPropertyName("output_item_count")] int OutputItemCount,
        List<string>? Disciplines,
        List<RecipeIngredientDto>? Ingredients,
        [property: JsonPropertyName("guild_ingredients")] List<JsonElement>? GuildIngredients);

    private sealed record RecipeIngredientDto([property: JsonPropertyName("item_id")] int ItemId, long Count);

    private sealed record PriceSideDto(long Quantity, [property: JsonPropertyName("unit_price")] long UnitPrice);

    private sealed record PriceDto(int Id, PriceSideDto? Buys, PriceSideDto? Sells);

    private sealed record CurrencyDto(int Id, string? Name);

    private sealed record MaterialCategoryDto(List<int>? Items);

    private sealed record AccountDto(string? Name, [property: JsonPropertyName("fractal_level")] int? FractalLevel);

    private sealed record StackDto(int Id, int Count);

    private sealed record WalletDto(int Id, long Value);

    private sealed record BagDto(List<StackDto?>? Inventory);

    private sealed record CharacterDto(string? Name, List<BagDto?>? Bags);

    private sealed record DyeSlotsDto(List<JsonElement>? Default);

    private sealed record SkinDetailsDto(
        string? Type,
        [property: JsonPropertyName("weight_class")] string? WeightClass,
        [property: JsonPropertyName("dye_slots")] DyeSlotsDto? DyeSlots);

    private sealed record SkinDto(int Id, string? Name, string? Type, string? Icon, string? Rarity, string? Description, List<string>? Restrictions, SkinDetailsDto? Details);

    private sealed record ColorMaterialDto(List<int>? Rgb);

    private sealed record ColorDto(int Id, string? Name, [property: JsonPropertyName("base_rgb")] List<int>? BaseRgb, ColorMaterialDto? Cloth, List<string>? Categories);

    private sealed record CharacterCoreDto(string? Race, string? Gender, string? Profession);

    private sealed record EquipmentPieceDto(string? Slot, int? Skin, List<int?>? Dyes);

    private sealed record EquipmentDto(List<EquipmentPieceDto>? Equipment);

    private sealed record ErrorDto(string? Text);

    private sealed record MasteryLevelDto(
        string? Name,
        [property: JsonPropertyName("point_cost")] int PointCost,
        [property: JsonPropertyName("exp_cost")] long ExpCost);

    private sealed record MasteryDto(int Id, string? Name, string? Region, int Order, List<MasteryLevelDto?>? Levels);

    private sealed record AccountMasteryDto(int Id, int Level);

    private sealed record RegionPointsDto(string? Region, int Spent, int Earned);

    private sealed record MasteryPointsDto(List<RegionPointsDto?>? Totals, List<int>? Unlocked);

    private sealed record AchievementDto(int Id, bool Done, int? Current, int? Max, List<int>? Bits);

    private sealed record CategoryDto(int Id, string? Name, List<JsonElement>? Achievements);

    private sealed record AchievementBitDto(string? Type, int? Id, string? Text);

    private sealed record AchievementDefinitionDto(int Id, string? Name, string? Description, List<string>? Flags, List<AchievementBitDto?>? Bits);

    private sealed record PoiDto(string? Name, string? Type, List<double>? Coord, [property: JsonPropertyName("chat_link")] string? ChatLink);

    private sealed record SectorDto(string? Name, List<double>? Coord);

    private sealed record TaskDto(string? Objective, List<double>? Coord);

    private sealed record FloorMapDto(
        string? Name,
        [property: JsonPropertyName("map_rect")] List<List<double>?>? MapRect,
        [property: JsonPropertyName("continent_rect")] List<List<double>?>? ContinentRect,
        [property: JsonPropertyName("points_of_interest")] Dictionary<string, PoiDto?>? PointsOfInterest,
        Dictionary<string, SectorDto?>? Sectors,
        Dictionary<string, TaskDto?>? Tasks);

    private sealed record RegionDto(string? Name, Dictionary<string, FloorMapDto?>? Maps);

    private sealed record FloorDto(Dictionary<string, RegionDto?>? Regions);
}
