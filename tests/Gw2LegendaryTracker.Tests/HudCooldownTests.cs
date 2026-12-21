using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class HudCooldownTests
{
    [Fact]
    public void Two_consistent_samples_are_required_and_unreadable_is_unknown()
    {
        var hud = new HudCooldowns();
        hud.Observe("F1", "17", 0);
        Assert.Null(hud.Get("F1", 0));
        hud.Observe("F1", "16", 200);
        Assert.Equal(16m, hud.Get("F1", 210));
        Assert.Null(hud.Get("F2", 210));
        hud.Observe("F1", "26", 400);
        Assert.Null(hud.Get("F1", 400));
        hud.Observe("F1", "26", 600);
        Assert.Equal(26m, hud.Get("F1", 605));
        hud.Observe("F1", null, 800);
        Assert.Null(hud.Get("F1", 800));
    }

    [Fact]
    public void Frozen_and_expired_digits_are_removed()
    {
        var hud = new HudCooldowns();
        for (var n = 0; n <= 2000; n += 200) hud.Observe("7", "2", n);
        Assert.Null(hud.Get("7", 2000));
        hud.Observe("7", "1", 2200);
        Assert.Equal(1m, hud.Get("7", 2200));
        Assert.Null(hud.Get("7", 3200));
        hud.Observe("7", "0,8", 3500);
        hud.Observe("7", "0.5", 3700);
        Assert.Equal(0.5m, hud.Get("7", 3700));
        hud.Clear();
        Assert.Null(hud.Get("7", 3700));
    }

    [Theory]
    [InlineData("F2")]
    [InlineData("0")]
    [InlineData("01")]
    [InlineData("1:20")]
    [InlineData("-3")]
    [InlineData("301")]
    [InlineData("2.5s")]
    public void Ignore_non_cooldown_text(string input) => Assert.False(HudCooldowns.TrySeconds(input, out _));

    [Fact]
    public void Slot_follows_build_order_independent_of_physical_bindings()
    {
        var lib = new PracticeLibrary();
        var skill = new PracticeStep(76806, "Obliterate", 0);
        var plan = new PracticePlan("Example", "Test", [skill], []) { Morphs = [76806, 77103, 77163] };
        lib.ProfessionKeys[1] = "Mouse 4";
        Assert.Equal("F2", lib.HudSlot(plan, skill));
        lib.AssignProfession(plan, skill.Id, 4);
        Assert.Equal("F4", lib.HudSlot(plan, skill));
        lib.AssignUtility(plan, 1, 200);
        Assert.Equal("8", lib.HudSlot(plan, new PracticeStep(200, "Kit", 0, "Utility")));
        Assert.Equal("2", lib.HudSlot(plan, new PracticeStep(300, "Strike", 0, "Weapon_2")));
        Assert.Empty(lib.HudSlot(plan, new PracticeStep(400, "Unknown", 0)));
    }
}
