using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Handbook;
using Gw2LegendaryTracker.Core.Settings;

namespace Gw2LegendaryTracker.Tests;

public sealed class HandbookTests
{
    [Fact]
    public void Every_scale_maps_to_one_island_and_one_tier()
    {
        Assert.Equal(Enumerable.Range(1, 100), HandbookCatalog.Scales.Select(s => s.Level));
        Assert.Equal(25, HandbookCatalog.Scales.Select(x => x.Guide.MapId).Distinct().Count());
        foreach (var group in HandbookCatalog.Scales.GroupBy(x => x.Guide.MapId))
        {
            Assert.Equal([1, 2, 3, 4], group.Select(x => x.Tier));
            Assert.Same(group.First().Guide, HandbookCatalog.ForMap(group.Key));
        }

        Assert.Equal(8, HandbookCatalog.Scales.Single(x => x.Level == 20).AgonyResistance);
        Assert.Equal(150, HandbookCatalog.Scales[^1].AgonyResistance);
    }

    [Fact]
    public void Every_encounter_has_mechanics_and_a_dps_action()
    {
        Assert.Equal(23, HandbookCatalog.Raids.Count);
        foreach (var instance in HandbookCatalog.Raids.Concat(HandbookCatalog.Scales.Select(s => s.Guide)))
        {
            Assert.Same(instance, HandbookCatalog.ForMap(instance.MapId));
            Assert.NotEmpty(instance.Encounters);
            Assert.All(instance.Encounters, boss =>
            {
                Assert.NotEmpty(boss.Name);
                Assert.NotEmpty(boss.First);
                Assert.NotEmpty(boss.Second);
                Assert.NotEmpty(boss.Dps);
            });
        }
    }

    [Fact]
    public void Tier_shortcuts_keep_the_chosen_scale_and_correct_link()
    {
        var book = new HandbookViewModel(new SessionSettings(), _ => { });
        book.Open(true);
        book.BrowseTierCommand.Execute("3");
        Assert.Equal(25, book.Scales.Count);
        Assert.Equal(51, book.Scale?.Level);
        book.Scale = book.Scales[1];
        book.BrowseTierCommand.Execute("0");
        Assert.Equal(52, book.Scale?.Level);
        Assert.Equal("/wiki/Volcanic_Fractal", book.GuideLink.AbsolutePath);
        book.Open(false);
        Assert.Equal("/wiki/Spirit_Vale", book.GuideLink.AbsolutePath);
    }

    [Fact]
    public void Live_island_filters_scales_without_guessing_difficulty_or_writing_settings()
    {
        SessionSettings? saved = null;
        var book = new HandbookViewModel(new SessionSettings(), update => saved = update(new SessionSettings()));
        book.Open(true);
        book.Observe(Live(947));
        Assert.Null(book.Scale);
        Assert.Equal("Uncategorized", book.Location);
        Assert.Equal([2, 36, 62, 79], book.Scales.Select(x => x.Level));
        Assert.Null(saved);
        book.Scale = book.Scales[1];
        Assert.Equal(36, saved?.FractalLevel);
        book.Observe(Live(954));
        Assert.Null(book.Scale);
        book.Observe(new GameLink(GameLinkState.Stale, null));
        Assert.False(book.IsFiltered);
        Assert.Equal(36, book.Scale?.Level);
        book.FollowGame = false;
        book.Observe(Live(954));
        Assert.Equal(100, book.Scales.Count);
        Assert.Equal(36, book.Scale?.Level);
    }

    [Fact]
    public void Live_raid_never_overrides_an_explicit_browse_choice()
    {
        var book = new HandbookViewModel(new SessionSettings(), _ => { });
        book.Open(false);
        book.Observe(Live(1188));
        Assert.Equal(1188, book.Raid.MapId);
        book.Boss = book.Raid.Encounters[3];
        book.Observe(Live(1188));
        Assert.Equal("Deimos", book.Boss.Name);
        book.Raid = book.Raids[0];
        Assert.False(book.FollowGame);
        book.Observe(Live(1564));
        Assert.Equal("Vale Guardian", book.Boss.Name);
        book.FollowGame = true;
        Assert.Equal("Greer", book.Boss.Name);
        book.Observe(Live(99999));
        Assert.Equal("Vale Guardian", book.Boss.Name);
        Assert.Null(HandbookCatalog.ForMap(1571));
    }

    private static GameLink Live(int id) => new(GameLinkState.Live, new PlayerPosition(id, 0, 0, 0, 0, 0, 0, 0));
}
