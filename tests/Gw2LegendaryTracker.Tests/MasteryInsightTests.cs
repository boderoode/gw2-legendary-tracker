using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.Core.Links;
using Gw2LegendaryTracker.Core.Masteries;

namespace Gw2LegendaryTracker.Tests;

public sealed class MasteryInsightTests
{
    private sealed class Clock : TimeProvider
    {
        public long Seconds { get; set; }
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
    }

    [Fact]
    public void Snapshot_includes_all_regions_special_names_and_unique_points()
    {
        var all = MasteryInsight.All;
        Assert.Equal(291, all.Count);
        Assert.Equal(all.Count, all.DistinctBy(x => x.PointId).Count());
        Assert.Equal(all.Count, all.DistinctBy(x => x.AchievementId).Count());
        Assert.Equal([9, 42, 67, 28, 45, 32, 34, 34],
            new InsightsViewModel(new Clock(), _ => { }, Path.GetRandomFileName()).Expansions
                .Select(region => all.Count(i => i.Expansion == region)).ToArray());
        Assert.Contains(all, i => i.Zone == "Dragon's End" && i.Name == "Thirsty Tourist");
        Assert.Contains(all, i => i.Zone == "Salvation Pass (raid)");
        Assert.All(all, i => Assert.True(ItemLinks.IsSafe(i.Guide) && i.Zone.Length > 0 && i.Title.Length > 0));
    }

    [Fact]
    public void Synced_points_use_reward_id_and_absent_snapshots_stay_unknown()
    {
        var item = MasteryInsight.All.Single(i => i.AchievementId == 2143);
        Assert.Null(item.Collected(null));
        var empty = MasteryAccountProgress.Empty(DateTimeOffset.UnixEpoch);
        Assert.False(item.Collected(empty with { Unlocked = [2143] }));
        Assert.True(item.Collected(empty with { Unlocked = [119] }));
        Assert.True(item.Collected(empty with { Achievements = [new(2143, true, 1, 1)] }));
    }

    [Fact]
    public void Matched_plan_estimate_overrides_budget_until_a_personal_time_is_saved()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new Clock();
            var view = new InsightsViewModel(clock, _ => { }, Path.Combine(folder.FullName, "times.json"))
                { Expansion = "Heart of Thorns", Search = "Lastgear" };
            var step = new MasteryStep("a", "Insight", "", MasteryStepType.MasteryPoint, "Maguuma",
                null, null, 2143, null, null, 12, MasteryPriority.Normal, [], [], null);
            view.Update(null, new MasteryPlan("Test", null, "", "", [], [new("p", "Plan", "", [step])]));
            var row = Assert.Single(view.Rows);
            Assert.Equal("Plan · 12 min", row.Duration);
            view.StartCommand.Execute(row.Insight);
            clock.Seconds = 185;
            view.StopCommand.Execute(null);
            Assert.Equal("Your time · 3m 05s", Assert.Single(view.Rows).Duration);
            view.ResetCommand.Execute(row.Insight);
            Assert.Equal(720, Assert.Single(view.Rows).Seconds);
            view.Update(null);
            Assert.Equal(300, Assert.Single(view.Rows).Seconds);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Timed_route_survives_reload_and_preserves_filters_and_synced_status()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new Clock();
            var path = Path.Combine(folder.FullName, "times.json");
            var view = new InsightsViewModel(clock, _ => { }, path)
            {
                Expansion = "Heart of Thorns", Zone = "Auric Basin", Minutes = 10, Search = "lastgear"
            };
            var row = Assert.Single(view.Rows);
            Assert.Null(row.Done);
            Assert.Equal(600, row.Seconds);
            view.StartCommand.Execute(row.Insight);
            clock.Seconds = 93;
            view.StopCommand.Execute(null);
            var restored = new InsightsViewModel(clock, _ => { }, path) { Search = "lastgear" };
            Assert.Equal("Heart of Thorns", restored.Expansion);
            Assert.Equal(10, restored.Minutes);
            Assert.Equal(93, Assert.Single(restored.Rows).Seconds);
            Assert.Contains("1m 33s", restored.Estimate);
            restored.Update(MasteryAccountProgress.Empty(DateTimeOffset.UnixEpoch) with { Unlocked = [119] });
            Assert.Contains("0 min", restored.Estimate);
            restored.OpenOnly = true;
            Assert.Empty(restored.Rows);
            restored.Update(null);
            Assert.Null(Assert.Single(restored.Rows).Done);
            restored.Expansion = "Visions of Eternity";
            Assert.Equal(34, restored.Rows.Count);
            restored.Zone = "Leyspring Hollows";
            Assert.Equal(7, restored.Rows.Count);
        }
        finally { folder.Delete(true); }
    }
}
