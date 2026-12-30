using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Goals;
using Gw2LegendaryTracker.Infrastructure.Persistence;
using static Gw2LegendaryTracker.Tests.CollectionTestData;

namespace Gw2LegendaryTracker.Tests;

public sealed class CollectionPersistenceTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private static CollectionDefinition Definition(int id = 2571, bool hidden = false) =>
        new(id, "Testcollectie I", "Eerste deel.", hidden, [new(0, 70001, null), new(1, null, "Praat met iemand")]);

    private static async Task<TempDatabase> Migrated()
    {
        var temp = new TempDatabase();
        await temp.Database.MigrateAsync();
        return temp;
    }

    [Fact]
    public async Task Collections_round_trip_with_their_bits_category_and_time()
    {
        using var temp = await Migrated();
        var store = new SqliteCollectionStore(temp.Database);
        Assert.Null((await store.LoadCollectionsAsync()).FetchedUtc);

        await store.SaveCollectionsAsync([new(Definition(2447, hidden: true), "Legendary Weapons", 1), new(Definition(), "Legendary Weapons", 0)], At);
        var stored = await store.LoadCollectionsAsync();

        Assert.Equal(At, stored.FetchedUtc);
        Assert.Equal([2571, 2447], stored.Collections.Select(c => c.Definition.AchievementId));
        Assert.Equal(Definition(), stored.Collections[0].Definition);
        Assert.True(stored.Collections[1].Definition.IsHidden);
    }

    [Fact]
    public async Task Saving_collections_again_replaces_the_old_ones()
    {
        using var temp = await Migrated();
        var store = new SqliteCollectionStore(temp.Database);

        await store.SaveCollectionsAsync([new(Definition(1), "A", 0), new(Definition(2), "A", 1)], At);
        await store.SaveCollectionsAsync([new(Definition(2), "A", 0)], At.AddDays(1));

        Assert.Equal([2], (await store.LoadCollectionsAsync()).Collections.Select(c => c.Definition.AchievementId));
    }

    [Fact]
    public async Task The_world_map_round_trips_with_its_rectangles_and_places()
    {
        using var temp = await Migrated();
        var store = new SqliteCollectionStore(temp.Database);
        Assert.Null(await store.LoadWorldAsync());

        await store.SaveWorldAsync(World(), At);
        var stored = (await store.LoadWorldAsync())!;

        Assert.Equal(At, stored.FetchedUtc);
        Assert.Equal(World().Maps, stored.World.Maps);
        Assert.Equal(World().Places, stored.World.Places);
    }

    [Fact]
    public async Task Wiki_pages_are_cached_also_when_missing_and_titles_match_like_on_the_wiki()
    {
        using var temp = await Migrated();
        var store = new SqliteCollectionStore(temp.Database);

        await store.SaveWikiPageAsync("Oude_Steen (trophy)", "{{Item infobox}}", At);
        await store.SaveWikiPageAsync("Bestaat niet", null, At);
        await store.SaveWikiPageAsync("oude Steen (trophy)", "nieuw", At.AddDays(1));

        Assert.Equal(new CachedWikiPage("nieuw", At.AddDays(1)), await store.GetWikiPageAsync("Oude Steen (trophy)"));
        Assert.Equal(new CachedWikiPage(null, At), await store.GetWikiPageAsync("Bestaat niet"));
        Assert.Null(await store.GetWikiPageAsync("Nooit opgehaald"));
    }

    [Fact]
    public async Task Located_steps_round_trip_per_collection()
    {
        using var temp = await Migrated();
        var store = new SqliteCollectionStore(temp.Database);
        await store.SaveCollectionsAsync([new(Definition(), "A", 0)], At);
        var exact = new StepLocation(LocationSource.WikiExact, 1, "Testvallei", 1500.5, 1499.25, null, "bij Oude Wachter", "[&BAEAAAA=]");
        CollectionStep[] steps =
        [
            new(2571, Definition().Bits[0], "Oude Steen", "Testvallei", "Neem een afdruk.", exact),
            new(2571, Definition().Bits[1], "Praat met iemand", null, null, StepLocation.Nowhere("niet aan een plek gebonden")),
        ];
        Assert.Null(await store.GetLocatedUtcAsync(2571));

        await store.ReplaceStepsAsync(2571, steps, At);

        Assert.Equal(steps, await store.LoadStepsAsync(2571));
        Assert.Equal(At, await store.GetLocatedUtcAsync(2571));
        Assert.Empty(await store.LoadStepsAsync(2447));
    }

    [Fact]
    public async Task Account_progress_is_replaced_as_a_whole()
    {
        using var temp = await Migrated();
        var store = new SqliteCollectionStore(temp.Database);
        Assert.Null(await store.LoadProgressAsync());

        await store.SaveProgressAsync(new(At, [new(2571, false, [0, 3]), new(2447, true, [])]));
        await store.SaveProgressAsync(new(At.AddHours(1), [new(2571, false, [0, 3, 4])]));
        var progress = (await store.LoadProgressAsync())!;

        Assert.Equal(At.AddHours(1), progress.CapturedUtc);
        Assert.Equal([new AccountAchievementBits(2571, false, [0, 3, 4])], progress.Achievements);
        Assert.Null(progress.Of(2447));
    }

    [Fact]
    public async Task Own_marks_are_set_moved_removed_and_replaced()
    {
        using var temp = await Migrated();
        var store = new SqliteMarkStore(temp.Database);
        var mark = new OwnMark(2571, 3, 26, -180.75, 18.5, 323.25, At);

        await store.SetOwnMarkAsync(mark);
        await store.SetOwnMarkAsync(mark with { XMeters = 1, CreatedUtc = At.AddMinutes(5) });
        await store.SetOwnMarkAsync(new OwnMark(2571, 4, 26, 0, 0, 0, At));
        await store.RemoveOwnMarkAsync(2571, 4);

        Assert.Equal([mark with { XMeters = 1, CreatedUtc = At.AddMinutes(5) }], await store.LoadOwnMarksAsync());

        await store.ReplaceOwnMarksAsync([new OwnMark(1, 1, 1, 1, 1, 1, At)]);
        Assert.Equal(1, Assert.Single(await store.LoadOwnMarksAsync()).AchievementId);
    }

    [Fact]
    public async Task Importing_a_pack_again_replaces_only_that_packs_markers()
    {
        using var temp = await Migrated();
        var store = new SqliteMarkStore(temp.Database);

        await store.ReplacePackAsync("Pack A", [new("Pack A", 2571, 0, 26, 1, 2, 3), new("Pack A", 2571, 1, 26, 4, 5, 6)]);
        await store.ReplacePackAsync("Pack B", [new("Pack B", 2447, 0, 50, 7, 8, 9)]);
        await store.ReplacePackAsync("Pack A", [new("Pack A", 2571, 2, 26, 1, 1, 1)]);

        Assert.Equal(["Pack A:2", "Pack B:0"], (await store.LoadPackMarkersAsync()).Select(m => $"{m.Pack}:{m.Bit}"));

        await store.RemovePackAsync("Pack B");
        Assert.Equal("Pack A", Assert.Single(await store.LoadPackMarkersAsync()).Pack);
    }

    [Fact]
    public async Task Trail_points_survive_pack_import_and_reload()
    {
        using var temp = await Migrated();
        var store = new SqliteMarkStore(temp.Database);
        using var stream = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            using (var xml = new StreamWriter(zip.CreateEntry("markers.xml").Open()))
            {
                xml.Write("""<OverlayData><Trail achievementId="5786" trailData="route.trl"/></OverlayData>""");
            }
            using var writer = new BinaryWriter(zip.CreateEntry("Route.trl").Open());
            writer.Write(0);
            writer.Write(1165);
            foreach (var value in new float[] { 1, 2, 3, 5, 6, 7 }) writer.Write(value);
        }
        stream.Position = 0;
        var pack = Infrastructure.Markers.TacoPackReader.Read(stream, "paths");
        await store.ReplacePackAsync(pack.Pack, pack.Markers);
        var marker = Assert.Single(await store.LoadPackMarkersAsync());
        Assert.Equal("5786:0", marker.Key);
        Assert.Equal(new System.Numerics.Vector3(5, 6, 7), marker.Trail![1]);
    }

    [Fact]
    public async Task A_version_10_database_is_migrated_to_12_without_losing_user_data()
    {
        using var temp = new TempDatabase();
        await using (var connection = await temp.Database.OpenAsync())
        {
            await using var command = connection.CreateCommand();
            command.CommandText = string.Join("\n", Migrations.All.Take(10)) + "\nPRAGMA user_version = 10;";
            await command.ExecuteNonQueryAsync();
        }

        await new SqliteGoalStore(temp.Database).SaveAsync([new Goal(30704, 1, "behouden")]);

        await temp.Database.MigrateAsync();

        Assert.Equal("behouden", Assert.Single(await new SqliteGoalStore(temp.Database).LoadAsync()).Note);
        Assert.Empty(await new SqliteMarkStore(temp.Database).LoadOwnMarksAsync());
        Assert.Null(await new SqliteCollectionStore(temp.Database).LoadWorldAsync());
        Assert.Equal(12, Migrations.All.Count);
    }
}

public sealed class OwnMarkExportTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Own_marks_travel_in_a_version_3_export()
    {
        OwnMark[] marks = [new(2571, 3, 26, -180.75, 18.5, 323.25, At), new(2447, 0, 50, 1, 2, 3, At.AddDays(1))];

        var json = Gw2LegendaryTracker.Core.Export.UserDataSerializer.Serialize(new Gw2LegendaryTracker.Core.Settings.AppSettings(), [], At, ownMarks: marks);
        var result = Gw2LegendaryTracker.Core.Export.UserDataSerializer.Parse(json);

        Assert.Contains("\"version\": 3", json, StringComparison.Ordinal);
        Assert.Empty(result.Warnings);
        Assert.Equal(marks.OrderBy(m => m.AchievementId), result.OwnMarks!);
    }

    [Fact]
    public void An_export_without_marks_keeps_the_marks_there_are()
    {
        var json = Gw2LegendaryTracker.Core.Export.UserDataSerializer.Serialize(new Gw2LegendaryTracker.Core.Settings.AppSettings(), [], At);

        Assert.Contains("\"ownMarks\": null", json, StringComparison.Ordinal);
        Assert.Null(Gw2LegendaryTracker.Core.Export.UserDataSerializer.Parse(json).OwnMarks);
    }

    [Fact]
    public void Impossible_marks_are_skipped_and_the_last_mark_of_a_step_counts()
    {
        var result = Gw2LegendaryTracker.Core.Export.UserDataSerializer.Parse("""
            {"format":"gw2-legendary-tracker-export","version":3,"goals":[],"ownMarks":[
              {"achievementId":2571,"bit":3,"mapId":26,"x":1,"height":2,"z":3,"createdUtc":"2026-11-24T12:00:00+00:00"},
              {"achievementId":2571,"bit":3,"mapId":26,"x":9,"height":9,"z":9,"createdUtc":"niet een datum"},
              {"achievementId":0,"bit":1,"mapId":26,"x":1,"height":2,"z":3},
              {"achievementId":1,"bit":-1,"mapId":26,"x":1,"height":2,"z":3},
              null
            ]}
            """);

        Assert.True(result.Succeeded, result.Error);
        var mark = Assert.Single(result.OwnMarks!);
        Assert.Equal(9, mark.XMeters);
        Assert.Equal(DateTimeOffset.UnixEpoch, mark.CreatedUtc);
        Assert.Contains(result.Warnings, w => w.StartsWith("3 eigen markering(en) waren ongeldig", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Importing_a_file_replaces_the_own_marks()
    {
        using var temp = new TempDatabase();
        await temp.Database.MigrateAsync();
        using var marks = new MarkService(new SqliteMarkStore(temp.Database));
        await marks.SetOwnMarkAsync(new OwnMark(1, 1, 1, 1, 1, 1, At));
        var state = new Gw2LegendaryTracker.Core.State.AppState(new FakeSettingsStore(), new Gw2LegendaryTracker.Core.Settings.AppSettings());
        var goals = new GoalService(new SqliteGoalStore(temp.Database));
        var transfer = new Gw2LegendaryTracker.Core.Export.UserDataTransferService(state, goals, marks: marks);
        var json = Gw2LegendaryTracker.Core.Export.UserDataSerializer.Serialize(new Gw2LegendaryTracker.Core.Settings.AppSettings(), [], At, ownMarks: [new OwnMark(2571, 3, 26, 5, 6, 7, At)]);

        var outcome = await transfer.ImportAsync(json);

        Assert.True(outcome.Succeeded, outcome.Message);
        Assert.Contains("1 eigen markering(en)", outcome.Message, StringComparison.Ordinal);
        Assert.Equal(["2571:3"], marks.OwnMarks.Keys);
        Assert.Contains("\"achievementId\": 2571", transfer.Export(), StringComparison.Ordinal);
    }
}
