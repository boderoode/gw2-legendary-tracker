using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Handbook;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Infrastructure.Persistence;

namespace Gw2LegendaryTracker.Tests;

public sealed class HandbookSessionTests
{
    [Fact]
    public void Rotation_preserves_islands_and_exact_recommended_scales_across_tiers()
    {
        for (var day = 1; day <= 15; day++)
        {
            var date = new DateOnly(2026, 1, day);
            var expected = FractalRotation.ForDay(date, 1).Where(r => !r.Recommended).Select(r => r.Scale.Guide.MapId).Order().ToArray();
            Assert.Equal(3, expected.Distinct().Count());
            for (var tier = 1; tier <= 4; tier++)
            {
                var runs = FractalRotation.ForDay(date, tier);
                Assert.Equal(tier == 4 ? 3 : 4, runs.Count);
                Assert.All(runs, run => Assert.Equal(tier, run.Scale.Tier));
                Assert.Equal(expected, runs.Where(r => !r.Recommended).Select(r => r.Scale.Guide.MapId).Order());
                Assert.Equal(tier < 4, runs[^1].Recommended);
            }
        }

        Assert.Equal([1, 3, 22, 2], Levels(2027, 1, 1));
        Assert.Equal([9, 11, 12, 24], Levels(2026, 12, 17));
        Assert.Equal([33, 37, 39, 35], Levels(2026, 12, 17, 2));
        Assert.Equal([10, 18, 23, 5], Levels(2028, 2, 29));
        Assert.Equal(Levels(2028, 3, 1), Levels(2027, 3, 1));
        Assert.Equal(Levels(2028, 3, 1), Levels(2028, 1, 1));
    }

    private static int[] Levels(int year, int month, int day, int tier = 1) =>
        FractalRotation.ForDay(new DateOnly(year, month, day), tier).Select(r => r.Scale.Level).ToArray();

    [Fact]
    public void Daily_reset_uses_utc_and_leaves_the_manual_scale_untouched()
    {
        var home = new HomeViewModel(null, _ => { });
        home.StartCommand.Execute("Fractals");
        var book = home.Handbook;
        var local = new DateTimeOffset(2027, 1, 2, 0, 59, 59, TimeSpan.FromHours(1));
        book.RefreshDay(local);
        var run = book.Today[2];
        book.SelectRunCommand.Execute(run);
        Assert.Equal(22, book.Scale?.Level);
        Assert.True(book.Today[2].Selected);
        Assert.Contains("Nightmare", home.ContinueLabel, StringComparison.Ordinal);
        book.RefreshDay(local.AddSeconds(1));
        Assert.Equal(22, book.Scale?.Level);
        Assert.Equal(6, book.Today[^1].Scale.Level);
        book.Observe(new GameLink(GameLinkState.Live, new PlayerPosition(947, 0, 0, 0, 0, 0, 0, 0)));
        book.SelectRunCommand.Execute(book.Today[0]);
        Assert.Null(book.Scale);
        Assert.True(book.IsFiltered);
    }

    [Fact]
    public void Ar_advice_distinguishes_empty_invalid_and_insufficient_values()
    {
        var book = new HandbookViewModel(new SessionSettings(FractalLevel: 50), _ => Assert.Fail("AR is not account data"));
        book.Open(true);
        Assert.Contains("Optional", book.AgonyAdvice, StringComparison.Ordinal);
        book.AgonyInput = "-1";
        Assert.Contains("whole number", book.AgonyAdvice, StringComparison.Ordinal);
        book.AgonyInput = "60";
        Assert.Contains("Short by 1 AR", book.AgonyAdvice, StringComparison.Ordinal);
        Assert.Contains("60 AR + 1 × 9 = 69 AR", book.InfusionExample, StringComparison.Ordinal);
        Assert.Contains("scale 49", book.AgonyAdvice, StringComparison.Ordinal);
        book.AgonyInput = "150";
        Assert.Contains("scale 100", book.AgonyAdvice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Notes_follow_their_encounter_and_survive_sqlite_roundtrip()
    {
        using var temp = new TempDatabase();
        await temp.Database.MigrateAsync();
        var store = new SqliteSettingsStore(temp.Database);
        var settings = new AppSettings();
        var home = new HomeViewModel(settings.Session, session => settings = settings with { Session = session });
        home.StartCommand.Execute("Raids");
        var book = home.Handbook;
        book.DraftNote = "  Watch blues  ";
        book.SaveNoteCommand.Execute(null);
        book.ToggleFocusCommand.Execute(null);
        Assert.True(book.IsFocused);
        book.MoveBossCommand.Execute("previous");
        Assert.Equal("Vale Guardian", book.Boss.Name);
        book.MoveBossCommand.Execute("next");
        Assert.False(book.HasNote);
        book.DraftNote = "Unsaved draft";
        book.MoveBossCommand.Execute("previous");
        Assert.Equal("Watch blues", book.SavedNote);
        book.MoveBossCommand.Execute("next");
        Assert.Equal("Unsaved draft", book.DraftNote);
        home.StartCommand.Execute("Fractals");
        Assert.False(book.IsFocused);
        book.DraftNote = "Bring stones";
        book.SaveNoteCommand.Execute(null);
        book.Scale = book.Scales[27];
        Assert.Equal("Bring stones", book.SavedNote);
        await store.SaveAsync(settings);

        var loaded = await store.LoadAsync();
        var reopened = new HomeViewModel(loaded.Session, _ => { });
        reopened.ContinueCommand.Execute(null);
        Assert.Equal("Bring stones", reopened.Handbook.SavedNote);
        reopened.StartCommand.Execute("Raids");
        Assert.Empty(reopened.Handbook.DraftNote);
        reopened.Handbook.MoveBossCommand.Execute("previous");
        Assert.Equal("Watch blues", reopened.Handbook.SavedNote);
        reopened.Handbook.DraftNote = "";
        reopened.Handbook.SaveNoteCommand.Execute(null);
        Assert.False(reopened.Handbook.HasNote);
    }
}
