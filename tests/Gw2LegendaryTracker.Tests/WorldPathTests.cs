using System.Numerics;
using Gw2LegendaryTracker.Core.Collections;

namespace Gw2LegendaryTracker.Tests;

public sealed class WorldPathTests
{
    [Fact]
    public void Maw_checkpoints_descend_and_end_at_the_guardian()
    {
        var world = new WorldMap([new MapArea(1165, "Bloodstone Fen", 34816, 30338, 36352, 30978,
            new MapRect(-18432, -6144, 18432, 9216))], []);
        var task = ReturnJourney.Regalia.Parts.Single(p => p.AchievementId == 5766);
        var step = ReturnJourney.Locate(ReturnJourney.Regalia, task, world);
        var route = ReturnRoutes.Build(step, world);
        Assert.Equal(6, route.Count);
        Assert.Equal(route[0], step);
        Assert.InRange(route[^1].Location.Height!.Value, 39, 41);
        Assert.InRange(route[^1].Location.X!.Value, 35119, 35121);
        Assert.InRange(route[^1].Location.Y!.Value, 30767, 30769);
    }

    [Fact]
    public void Camera_projects_visible_points_and_culls_points_behind_it()
    {
        var camera = new WorldCamera(Vector3.Zero, Vector3.UnitZ, Vector3.UnitY, MathF.PI / 2, 1);
        Assert.Equal(new Vector2(800, 450), camera.Project(Vector3.UnitZ, 1600, 900));
        Assert.Equal(new Vector2(1250, 450), camera.Project(new Vector3(1, 0, 1), 1600, 900));
        Assert.Null(camera.Project(-Vector3.UnitZ, 1600, 900));
        Assert.Null(camera.Project(new Vector3(0, 3, 1), 1600, 900));
    }

    [Fact]
    public void Optional_tasks_do_not_delay_the_next_episode()
    {
        var episode = ReturnJourney.Groups.First(g => g.RequiredCount < g.StepCount);
        var done = episode.Parts.Take(episode.RequiredCount!.Value).Select(p => p.AchievementId).ToHashSet();
        var result = CollectionPresenter.Build(ReturnJourney.Regalia, new Dictionary<int, IReadOnlyList<CollectionStep>>(),
            new AccountCollectionProgress(DateTimeOffset.UnixEpoch, [.. done.Select(id => new AccountAchievementBits(id, true, []))]),
            new Dictionary<string, OwnMark>(), new Dictionary<string, PackMarker>(), new WorldMap([], []));
        Assert.DoesNotContain(result.Elsewhere, step => episode.Parts.Any(p => p.AchievementId == step.Step.AchievementId));
        Assert.Equal(done.Count, result.DoneCount);
        Assert.Equal(237, result.TotalCount);
    }

    [Fact]
    public void Return_tasks_are_independent_and_completed_tasks_leave_the_route()
    {
        Assert.Equal(23, ReturnJourney.Groups.Count);
        var group = ReturnJourney.Groups.Single(g => g.Name == "Return to Bloodstone Fen");
        var world = new WorldMap([new MapArea(1165, "Bloodstone Fen", 34900, 30000, 37000, 31000)],
            [new MapPlace("Colosseum of the Faithful", PlaceKind.Landmark, 1165, 35491, 30821, null)]);
        var steps = group.Parts.ToDictionary(p => p.AchievementId,
            p => (IReadOnlyList<CollectionStep>)[ReturnJourney.Locate(group, p, world)]);
        CollectionView Build(AccountCollectionProgress progress) =>
            CollectionPresenter.Build(group, steps, progress, new Dictionary<string, OwnMark>(), new Dictionary<string, PackMarker>(), world);
        var view = Build(AccountCollectionProgress.Empty);
        Assert.Equal(11, view.TotalCount);
        Assert.Contains(view.Route, leg => leg.Stop.Key == "5786:0");
        var updated = Build(new AccountCollectionProgress(DateTimeOffset.UnixEpoch, [new(5786, true, [])]));
        Assert.DoesNotContain(updated.Route, leg => leg.Stop.Key == "5786:0");
        Assert.Equal(2, updated.Route.Count);
    }
}
