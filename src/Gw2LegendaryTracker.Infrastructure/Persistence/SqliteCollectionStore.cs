using Gw2LegendaryTracker.Core.Collections;
using Microsoft.Data.Sqlite;

namespace Gw2LegendaryTracker.Infrastructure.Persistence;

/// <summary>Collections (public data), the maps of Tyria, fetched wiki pages, where steps are, and the account's progress.</summary>
public sealed class SqliteCollectionStore : ICollectionStore
{
    private const string CollectionsKey = "collections";
    private const string WorldKey = "world-map";

    private readonly SqliteDatabase _database;

    public SqliteCollectionStore(SqliteDatabase database) => _database = database;

    public async Task<StoredCollections> LoadCollectionsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        var bits = (await Sql.ReadAsync(connection, "SELECT achievement_id, bit, item_id, text FROM collection_bit ORDER BY achievement_id, bit;",
                r => (Id: r.GetInt32(0), Bit: new CollectionBit(r.GetInt32(1), Sql.NullableInt(r, 2), Sql.NullableString(r, 3))), cancellationToken).ConfigureAwait(false))
            .ToLookup(b => b.Id, b => b.Bit);
        var collections = await Sql.ReadAsync(connection,
            "SELECT achievement_id, name, description, is_hidden, category, sort_order FROM collection_definition ORDER BY category, sort_order, achievement_id;",
            r => new CollectionListing(
                new CollectionDefinition(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetInt32(3) != 0, [.. bits[r.GetInt32(0)]]),
                r.GetString(4),
                r.GetInt32(5)),
            cancellationToken).ConfigureAwait(false);

        return new StoredCollections(collections, await FetchedAsync(connection, CollectionsKey, cancellationToken).ConfigureAwait(false));
    }

    public async Task SaveCollectionsAsync(IReadOnlyCollection<CollectionListing> collections, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collections);
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await Sql.ExecuteAsync(connection, transaction, "DELETE FROM collection_bit; DELETE FROM collection_definition;", cancellationToken).ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction,
            "INSERT OR REPLACE INTO collection_definition (achievement_id, name, description, is_hidden, category, sort_order) VALUES ($id, $name, $description, $hidden, $category, $order);",
            collections, c => [c.Definition.AchievementId, c.Definition.Name, c.Definition.Description, c.Definition.IsHidden ? 1 : 0, c.Category, c.Order],
            cancellationToken, "$id", "$name", "$description", "$hidden", "$category", "$order").ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction,
            "INSERT OR REPLACE INTO collection_bit (achievement_id, bit, item_id, text) VALUES ($id, $bit, $item, $text);",
            collections.SelectMany(c => c.Definition.Bits.Select(b => (c.Definition.AchievementId, Bit: b))),
            b => [b.AchievementId, b.Bit.Index, b.Bit.ItemId, b.Bit.Text],
            cancellationToken, "$id", "$bit", "$item", "$text").ConfigureAwait(false);
        await StampAsync(connection, transaction, CollectionsKey, fetchedUtc, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<StoredWorld?> LoadWorldAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        if (await FetchedAsync(connection, WorldKey, cancellationToken).ConfigureAwait(false) is not { } fetched)
        {
            return null;
        }

        var maps = await Sql.ReadAsync(connection,
            "SELECT map_id, name, left_x, top_y, right_x, bottom_y, map_left, map_bottom, map_right, map_top FROM world_map ORDER BY map_id;",
            r => new MapArea(
                r.GetInt32(0), r.GetString(1), r.GetDouble(2), r.GetDouble(3), r.GetDouble(4), r.GetDouble(5),
                r.IsDBNull(6) ? null : new MapRect(r.GetDouble(6), r.GetDouble(7), r.GetDouble(8), r.GetDouble(9))),
            cancellationToken).ConfigureAwait(false);
        var places = await Sql.ReadAsync(connection, "SELECT map_id, name, kind, x, y, chat_link FROM world_place ORDER BY rowid;",
            r => (MapId: r.GetInt32(0), Name: r.GetString(1), Kind: r.GetString(2), X: r.GetDouble(3), Y: r.GetDouble(4), Chat: Sql.NullableString(r, 5)),
            cancellationToken).ConfigureAwait(false);

        return new StoredWorld(
            new WorldMap(maps, places
                .Where(p => Enum.TryParse<PlaceKind>(p.Kind, out _))
                .Select(p => new MapPlace(p.Name, Enum.Parse<PlaceKind>(p.Kind), p.MapId, p.X, p.Y, p.Chat))),
            fetched);
    }

    public async Task SaveWorldAsync(WorldMap world, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await Sql.ExecuteAsync(connection, transaction, "DELETE FROM world_place; DELETE FROM world_map;", cancellationToken).ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction,
            """
            INSERT OR REPLACE INTO world_map (map_id, name, left_x, top_y, right_x, bottom_y, map_left, map_bottom, map_right, map_top)
            VALUES ($id, $name, $l, $t, $r, $b, $ml, $mb, $mr, $mt);
            """,
            world.Maps, m => [m.MapId, m.Name, m.Left, m.Top, m.Right, m.Bottom, m.Inner?.Left, m.Inner?.Bottom, m.Inner?.Right, m.Inner?.Top],
            cancellationToken, "$id", "$name", "$l", "$t", "$r", "$b", "$ml", "$mb", "$mr", "$mt").ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction,
            "INSERT INTO world_place (map_id, name, kind, x, y, chat_link) VALUES ($map, $name, $kind, $x, $y, $chat);",
            world.Places, p => [p.MapId, p.Name, p.Kind.ToString(), p.X, p.Y, p.ChatLink],
            cancellationToken, "$map", "$name", "$kind", "$x", "$y", "$chat").ConfigureAwait(false);
        await StampAsync(connection, transaction, WorldKey, fetchedUtc, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CachedWikiPage?> GetWikiPageAsync(string title, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        var rows = await Sql.ReadAsync(connection, "SELECT wikitext, fetched_utc FROM wiki_page WHERE title = $title;",
            r => new CachedWikiPage(Sql.NullableString(r, 0), Sql.ParseDate(r.GetString(1))), cancellationToken, ("$title", Normalize(title))).ConfigureAwait(false);
        return rows.FirstOrDefault();
    }

    public async Task SaveWikiPageAsync(string title, string? wikitext, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await Sql.ExecuteAsync(connection, null, """
            INSERT INTO wiki_page (title, wikitext, fetched_utc) VALUES ($title, $text, $at)
            ON CONFLICT(title) DO UPDATE SET wikitext = excluded.wikitext, fetched_utc = excluded.fetched_utc;
            """, cancellationToken, ("$title", Normalize(title)), ("$text", wikitext), ("$at", Sql.Date(fetchedUtc))).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CollectionStep>> LoadStepsAsync(int achievementId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        var bits = (await Sql.ReadAsync(connection, "SELECT bit, item_id, text FROM collection_bit WHERE achievement_id = $id;",
                r => new CollectionBit(r.GetInt32(0), Sql.NullableInt(r, 1), Sql.NullableString(r, 2)), cancellationToken, ("$id", achievementId)).ConfigureAwait(false))
            .ToDictionary(b => b.Index);
        return await Sql.ReadAsync(connection,
            """
            SELECT bit, name, zone, hint, source, map_id, map_name, x, y, label, waypoint
            FROM collection_step WHERE achievement_id = $id ORDER BY bit;
            """,
            r => new CollectionStep(
                achievementId,
                bits.GetValueOrDefault(r.GetInt32(0)) ?? new CollectionBit(r.GetInt32(0), null, null),
                r.GetString(1),
                Sql.NullableString(r, 2),
                Sql.NullableString(r, 3),
                new StepLocation(
                    Enum.TryParse<LocationSource>(r.GetString(4), out var source) ? source : LocationSource.None,
                    Sql.NullableInt(r, 5), Sql.NullableString(r, 6), Sql.NullableDouble(r, 7), Sql.NullableDouble(r, 8), null,
                    r.GetString(9), Sql.NullableString(r, 10))),
            cancellationToken, ("$id", achievementId)).ConfigureAwait(false);
    }

    public async Task<DateTimeOffset?> GetLocatedUtcAsync(int achievementId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await Sql.ScalarAsync(connection, "SELECT located_utc FROM collection_located WHERE achievement_id = $id;", cancellationToken, ("$id", achievementId)).ConfigureAwait(false) is string text
            ? Sql.ParseDate(text)
            : null;
    }

    public async Task ReplaceStepsAsync(int achievementId, IReadOnlyCollection<CollectionStep> steps, DateTimeOffset locatedUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(steps);
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await Sql.ExecuteAsync(connection, transaction, "DELETE FROM collection_step WHERE achievement_id = $id;", cancellationToken, ("$id", achievementId)).ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction,
            """
            INSERT OR REPLACE INTO collection_step (achievement_id, bit, name, zone, hint, source, map_id, map_name, x, y, label, waypoint)
            VALUES ($id, $bit, $name, $zone, $hint, $source, $map, $mapName, $x, $y, $label, $waypoint);
            """,
            steps.Where(s => s.AchievementId == achievementId),
            s => [achievementId, s.Bit.Index, s.Name, s.Zone, s.Hint, s.Location.Source.ToString(), s.Location.MapId, s.Location.MapName, s.Location.X, s.Location.Y, s.Location.Label, s.Location.Waypoint],
            cancellationToken, "$id", "$bit", "$name", "$zone", "$hint", "$source", "$map", "$mapName", "$x", "$y", "$label", "$waypoint").ConfigureAwait(false);
        await Sql.ExecuteAsync(connection, transaction, """
            INSERT INTO collection_located (achievement_id, located_utc) VALUES ($id, $at)
            ON CONFLICT(achievement_id) DO UPDATE SET located_utc = excluded.located_utc;
            """, cancellationToken, ("$id", achievementId), ("$at", Sql.Date(locatedUtc))).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountCollectionProgress?> LoadProgressAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        if (await Sql.ScalarAsync(connection, "SELECT captured_utc FROM account_collection_capture WHERE id = 1;", cancellationToken).ConfigureAwait(false) is not string captured)
        {
            return null;
        }

        var bits = (await Sql.ReadAsync(connection, "SELECT achievement_id, bit FROM account_collection_bit ORDER BY achievement_id, bit;",
            r => (Id: r.GetInt32(0), Bit: r.GetInt32(1)), cancellationToken).ConfigureAwait(false)).ToLookup(b => b.Id, b => b.Bit);
        var achievements = await Sql.ReadAsync(connection, "SELECT achievement_id, done FROM account_collection ORDER BY achievement_id;",
            r => new AccountAchievementBits(r.GetInt32(0), r.GetInt32(1) != 0, [.. bits[r.GetInt32(0)]]), cancellationToken).ConfigureAwait(false);
        return new AccountCollectionProgress(Sql.ParseDate(captured), achievements);
    }

    public async Task SaveProgressAsync(AccountCollectionProgress progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await Sql.ExecuteAsync(connection, transaction, "DELETE FROM account_collection_bit; DELETE FROM account_collection;", cancellationToken).ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction, "INSERT OR REPLACE INTO account_collection (achievement_id, done) VALUES ($id, $done);",
            progress.Achievements, a => [a.Id, a.Done ? 1 : 0], cancellationToken, "$id", "$done").ConfigureAwait(false);
        await Sql.InsertAllAsync(connection, transaction, "INSERT OR REPLACE INTO account_collection_bit (achievement_id, bit) VALUES ($id, $bit);",
            progress.Achievements.SelectMany(a => a.Bits.Select(b => (a.Id, Bit: b))), b => [b.Id, b.Bit], cancellationToken, "$id", "$bit").ConfigureAwait(false);
        await Sql.ExecuteAsync(connection, transaction, """
            INSERT INTO account_collection_capture (id, captured_utc) VALUES (1, $at)
            ON CONFLICT(id) DO UPDATE SET captured_utc = excluded.captured_utc;
            """, cancellationToken, ("$at", Sql.Date(progress.CapturedUtc))).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Wiki titles are case-sensitive except for the first letter, and spaces equal underscores.</summary>
    private static string Normalize(string title)
    {
        var t = title.Trim().Replace('_', ' ');
        return t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t[1..];
    }

    private static async Task<DateTimeOffset?> FetchedAsync(SqliteConnection connection, string key, CancellationToken cancellationToken) =>
        await Sql.ScalarAsync(connection, "SELECT fetched_utc FROM public_data_meta WHERE key = $key;", cancellationToken, ("$key", key)).ConfigureAwait(false) is string text
            ? Sql.ParseDate(text)
            : null;

    private static Task StampAsync(SqliteConnection connection, SqliteTransaction transaction, string key, DateTimeOffset at, CancellationToken cancellationToken) =>
        Sql.ExecuteAsync(connection, transaction, """
            INSERT INTO public_data_meta (key, fetched_utc) VALUES ($key, $at)
            ON CONFLICT(key) DO UPDATE SET fetched_utc = excluded.fetched_utc;
            """, cancellationToken, ("$key", key), ("$at", Sql.Date(at)));
}
