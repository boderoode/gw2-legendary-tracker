namespace Gw2LegendaryTracker.Infrastructure.Persistence;

/// <summary>
/// Ordered schema migrations. The index + 1 of an entry is the schema version stored in <c>PRAGMA user_version</c>.
/// Never edit or reorder an entry that has shipped; append a new one instead.
/// </summary>
internal static class Migrations
{
    public static IReadOnlyList<string> All { get; } =
    [
        // v1: user data (settings). Item/recipe data lands in separate tables so it can be refreshed without touching user data.
        """
        CREATE TABLE user_setting (
            key   TEXT PRIMARY KEY NOT NULL,
            value TEXT NOT NULL
        ) WITHOUT ROWID;
        """,

        // v2: latest account snapshot (replaced as a whole on every successful sync).
        """
        CREATE TABLE sync_state (
            id           INTEGER PRIMARY KEY CHECK (id = 1),
            account_name TEXT NOT NULL,
            captured_utc TEXT NOT NULL
        );

        CREATE TABLE inventory_item (
            source         TEXT NOT NULL,
            character_name TEXT NOT NULL,
            item_id        INTEGER NOT NULL,
            count          INTEGER NOT NULL
        );
        CREATE INDEX ix_inventory_item_item ON inventory_item (item_id);

        CREATE TABLE wallet_currency (
            currency_id INTEGER PRIMARY KEY NOT NULL,
            value       INTEGER NOT NULL
        );
        """,

        // v3: public item data cache. Separate from user data; safe to refresh or clear.
        """
        CREATE TABLE item_info (
            item_id     INTEGER PRIMARY KEY NOT NULL,
            name        TEXT NOT NULL,
            icon_url    TEXT NULL,
            rarity      TEXT NOT NULL,
            fetched_utc TEXT NOT NULL
        );
        """,

        // v4: public recipe cache (API recipes only; locally imported recipes are loaded from files).
        """
        CREATE TABLE recipe (
            recipe_id               INTEGER PRIMARY KEY NOT NULL,
            output_item_id          INTEGER NOT NULL,
            output_count            INTEGER NOT NULL,
            disciplines             TEXT NOT NULL,
            requires_guild_upgrades INTEGER NOT NULL
        );
        CREATE INDEX ix_recipe_output ON recipe (output_item_id);

        CREATE TABLE recipe_ingredient (
            recipe_id INTEGER NOT NULL REFERENCES recipe (recipe_id) ON DELETE CASCADE,
            item_id   INTEGER NOT NULL,
            count     INTEGER NOT NULL
        );
        CREATE INDEX ix_recipe_ingredient_recipe ON recipe_ingredient (recipe_id);
        """,

        // v5: Legendary list (public data) and the user's goals (user data).
        """
        CREATE TABLE legendary_item (
            item_id INTEGER PRIMARY KEY NOT NULL
        );

        CREATE TABLE goal (
            item_id  INTEGER PRIMARY KEY NOT NULL,
            position INTEGER NOT NULL,
            quantity INTEGER NOT NULL,
            note     TEXT NOT NULL
        );

        CREATE TABLE goal_completed (
            goal_item_id INTEGER NOT NULL REFERENCES goal (item_id) ON DELETE CASCADE,
            item_id      INTEGER NOT NULL,
            PRIMARY KEY (goal_item_id, item_id)
        ) WITHOUT ROWID;
        """,

        // v6: when public lists were last fetched, and the forge recipes fetched per item (public data).
        // forge_lookup also records items that turned out to have no recipe, so they are not asked for again.
        """
        CREATE TABLE public_data_meta (
            key         TEXT PRIMARY KEY NOT NULL,
            fetched_utc TEXT NOT NULL
        ) WITHOUT ROWID;

        CREATE TABLE forge_lookup (
            item_id     INTEGER PRIMARY KEY NOT NULL,
            fetched_utc TEXT NOT NULL
        );

        CREATE TABLE forge_recipe (
            id             INTEGER PRIMARY KEY AUTOINCREMENT,
            output_item_id INTEGER NOT NULL,
            output_count   INTEGER NOT NULL,
            is_verified    INTEGER NOT NULL
        );
        CREATE INDEX ix_forge_recipe_output ON forge_recipe (output_item_id);

        CREATE TABLE forge_recipe_ingredient (
            recipe_id INTEGER NOT NULL REFERENCES forge_recipe (id) ON DELETE CASCADE,
            item_id   INTEGER NOT NULL,
            count     INTEGER NOT NULL
        );
        CREATE INDEX ix_forge_recipe_ingredient_recipe ON forge_recipe_ingredient (recipe_id);
        """,

        // v7: Trading Post prices (public data). listed = 0 records that the item is not on the Trading Post.
        """
        CREATE TABLE tp_price (
            item_id       INTEGER PRIMARY KEY NOT NULL,
            listed        INTEGER NOT NULL,
            buy_price     INTEGER NOT NULL,
            buy_quantity  INTEGER NOT NULL,
            sell_price    INTEGER NOT NULL,
            sell_quantity INTEGER NOT NULL,
            fetched_utc   TEXT NOT NULL
        );
        """,

        // v8: the user's own vendor offers (user data; exported with the goals).
        """
        CREATE TABLE acquisition (
            id           INTEGER PRIMARY KEY NOT NULL,
            item_id      INTEGER NOT NULL,
            output_count INTEGER NOT NULL,
            vendor_name  TEXT NOT NULL,
            location     TEXT NOT NULL
        );
        CREATE INDEX ix_acquisition_item ON acquisition (item_id);

        CREATE TABLE acquisition_cost (
            acquisition_id INTEGER NOT NULL REFERENCES acquisition (id) ON DELETE CASCADE,
            kind           INTEGER NOT NULL,
            ref_id         INTEGER NOT NULL,
            amount         INTEGER NOT NULL
        );
        CREATE INDEX ix_acquisition_cost_offer ON acquisition_cost (acquisition_id);
        """,

        // v9: cached wardrobe skins and dye colours (public data), and the looks the user saved (user data).
        """
        CREATE TABLE cosmetic_skin (
            id           INTEGER PRIMARY KEY NOT NULL,
            name         TEXT NOT NULL,
            icon_url     TEXT NULL,
            category     INTEGER NOT NULL,
            slot         TEXT NOT NULL,
            weight_class TEXT NULL,
            rarity       TEXT NOT NULL,
            races        TEXT NOT NULL,
            dye_slots    INTEGER NOT NULL,
            description  TEXT NULL
        );

        CREATE TABLE cosmetic_skin_fetch (
            id          INTEGER PRIMARY KEY NOT NULL CHECK (id = 1),
            fetched_utc TEXT NOT NULL
        );

        CREATE TABLE dye_color (
            id       INTEGER PRIMARY KEY NOT NULL,
            name     TEXT NOT NULL,
            red      INTEGER NOT NULL,
            green    INTEGER NOT NULL,
            blue     INTEGER NOT NULL,
            hue      TEXT NULL,
            material TEXT NULL,
            rarity   TEXT NULL
        );

        CREATE TABLE look_preset (
            id          TEXT PRIMARY KEY NOT NULL,
            name        TEXT NOT NULL,
            look_json   TEXT NOT NULL,
            updated_utc TEXT NOT NULL
        );
        """,

        // v10: masteries. The tracks are public data (fetched time in public_data_meta under "masteries"); the account's
        // mastery data is replaced on every mastery sync; the plan and its manual choices are user data (exported).
        """
        CREATE TABLE mastery (
            id         INTEGER PRIMARY KEY NOT NULL,
            name       TEXT NOT NULL,
            region     TEXT NOT NULL,
            sort_order INTEGER NOT NULL
        );

        CREATE TABLE mastery_level (
            mastery_id  INTEGER NOT NULL REFERENCES mastery (id) ON DELETE CASCADE,
            level_index INTEGER NOT NULL,
            name        TEXT NOT NULL,
            point_cost  INTEGER NOT NULL,
            exp_cost    INTEGER NOT NULL,
            PRIMARY KEY (mastery_id, level_index)
        ) WITHOUT ROWID;

        CREATE TABLE mastery_sync_state (
            id               INTEGER PRIMARY KEY CHECK (id = 1),
            state            TEXT NOT NULL,
            last_success_utc TEXT NULL,
            error            TEXT NULL
        );

        CREATE TABLE account_mastery_capture (
            id           INTEGER PRIMARY KEY CHECK (id = 1),
            captured_utc TEXT NOT NULL
        );

        CREATE TABLE account_mastery (
            mastery_id INTEGER PRIMARY KEY NOT NULL,
            level      INTEGER NOT NULL
        );

        CREATE TABLE account_mastery_points (
            region TEXT PRIMARY KEY NOT NULL,
            spent  INTEGER NOT NULL,
            earned INTEGER NOT NULL
        ) WITHOUT ROWID;

        CREATE TABLE account_mastery_unlocked (
            mastery_id INTEGER PRIMARY KEY NOT NULL
        );

        CREATE TABLE account_achievement (
            achievement_id INTEGER PRIMARY KEY NOT NULL,
            done           INTEGER NOT NULL,
            current        INTEGER NOT NULL,
            max            INTEGER NOT NULL
        );

        CREATE TABLE mastery_plan (
            id           INTEGER PRIMARY KEY CHECK (id = 1),
            plan_json    TEXT NOT NULL,
            imported_utc TEXT NOT NULL
        );

        CREATE TABLE mastery_step_override (
            step_id TEXT PRIMARY KEY NOT NULL,
            done    INTEGER NOT NULL
        ) WITHOUT ROWID;
        """,

        // v11: collections. Public data (fetched times in public_data_meta under "collections" and "world-map"): the
        // collection achievements, the maps and places of Tyria, and wiki pages as fetched. Derived data: where each step
        // is (refreshable from the wiki). Account data: the done bits, replaced on every collection sync. User data
        // (exported): own marks; markers from imported packs are kept until the pack is removed or imported again.
        """
        CREATE TABLE collection_definition (
            achievement_id INTEGER PRIMARY KEY NOT NULL,
            name           TEXT NOT NULL,
            description    TEXT NOT NULL,
            is_hidden      INTEGER NOT NULL,
            category       TEXT NOT NULL,
            sort_order     INTEGER NOT NULL
        );

        CREATE TABLE collection_bit (
            achievement_id INTEGER NOT NULL REFERENCES collection_definition (achievement_id) ON DELETE CASCADE,
            bit            INTEGER NOT NULL,
            item_id        INTEGER NULL,
            text           TEXT NULL,
            PRIMARY KEY (achievement_id, bit)
        ) WITHOUT ROWID;

        CREATE TABLE world_map (
            map_id     INTEGER PRIMARY KEY NOT NULL,
            name       TEXT NOT NULL,
            left_x     REAL NOT NULL,
            top_y      REAL NOT NULL,
            right_x    REAL NOT NULL,
            bottom_y   REAL NOT NULL,
            map_left   REAL NULL,
            map_bottom REAL NULL,
            map_right  REAL NULL,
            map_top    REAL NULL
        );

        CREATE TABLE world_place (
            map_id    INTEGER NOT NULL,
            name      TEXT NOT NULL,
            kind      TEXT NOT NULL,
            x         REAL NOT NULL,
            y         REAL NOT NULL,
            chat_link TEXT NULL
        );
        CREATE INDEX ix_world_place_map ON world_place (map_id);

        CREATE TABLE wiki_page (
            title       TEXT PRIMARY KEY NOT NULL,
            wikitext    TEXT NULL,
            fetched_utc TEXT NOT NULL
        ) WITHOUT ROWID;

        CREATE TABLE collection_step (
            achievement_id INTEGER NOT NULL,
            bit            INTEGER NOT NULL,
            name           TEXT NOT NULL,
            zone           TEXT NULL,
            hint           TEXT NULL,
            source         TEXT NOT NULL,
            map_id         INTEGER NULL,
            map_name       TEXT NULL,
            x              REAL NULL,
            y              REAL NULL,
            label          TEXT NOT NULL,
            waypoint       TEXT NULL,
            PRIMARY KEY (achievement_id, bit)
        ) WITHOUT ROWID;

        CREATE TABLE collection_located (
            achievement_id INTEGER PRIMARY KEY NOT NULL,
            located_utc    TEXT NOT NULL
        );

        CREATE TABLE account_collection_capture (
            id           INTEGER PRIMARY KEY CHECK (id = 1),
            captured_utc TEXT NOT NULL
        );

        CREATE TABLE account_collection (
            achievement_id INTEGER PRIMARY KEY NOT NULL,
            done           INTEGER NOT NULL
        );

        CREATE TABLE account_collection_bit (
            achievement_id INTEGER NOT NULL,
            bit            INTEGER NOT NULL,
            PRIMARY KEY (achievement_id, bit)
        ) WITHOUT ROWID;

        CREATE TABLE own_mark (
            achievement_id INTEGER NOT NULL,
            bit            INTEGER NOT NULL,
            map_id         INTEGER NOT NULL,
            x              REAL NOT NULL,
            height         REAL NOT NULL,
            z              REAL NOT NULL,
            created_utc    TEXT NOT NULL,
            PRIMARY KEY (achievement_id, bit)
        ) WITHOUT ROWID;

        CREATE TABLE pack_marker (
            pack           TEXT NOT NULL,
            achievement_id INTEGER NOT NULL,
            bit            INTEGER NOT NULL,
            map_id         INTEGER NOT NULL,
            x              REAL NOT NULL,
            height         REAL NOT NULL,
            z              REAL NOT NULL
        );
        CREATE INDEX ix_pack_marker_step ON pack_marker (achievement_id, bit);
        """,
        "ALTER TABLE pack_marker ADD COLUMN trail BLOB;",
    ];
}
