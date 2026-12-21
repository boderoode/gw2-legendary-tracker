using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class CombatLogMeterTests
{
    private const string Strike = "You hit Golem for 1,254 using Rocket Fist.";
    private const string Critical = "You critically hit Golem for 2799 using Blunderbuss.";
    private const string Burn = "You hit Golem for 465 using Burning.";

    [Fact]
    public void Linked_conditions_are_distinct_from_wrapped_skill_names_and_healing()
    {
        var meter = new CombatLogMeter();
        meter.Observe([], 0, false);
        meter.Observe([
            "[7:19 PM]",
            "You hit Golem for 428 using [Burning].",
            "You hit Golem for 133 using [Burning Speed].",
            "You critically hit Golem for 114 using [Burning",
            "Speed].",
            "[7:20 PM] You hit Golem for 437 using [Burning].",
            "You hit Golem for 135 using [Burning Speed].",
            "You hit Golem for 437 using [Burning].",
            "You hit Golem for 437 using [Burning].",
            "You heal yourself for 3,423 using [Heal].",
            "Golem hits you for 145 using Poisoned."
        ], 100, true);
        Assert.Equal(7, meter.Hits);
        Assert.Equal(382, meter.Read(200).Strike);
        Assert.Equal(1739, meter.Read(200).Condition);
    }

    [Fact]
    public void First_frame_is_a_baseline_and_scrolling_adds_only_new_damage()
    {
        var meter = new CombatLogMeter();
        meter.Observe([Strike, Burn], 500, false);
        Assert.Equal(0, meter.Hits);
        meter.Observe([Strike, Burn, Critical], 1000, true);
        meter.Observe([Burn, Critical, Strike], 1500, true);
        meter.Observe([Burn, Critical, Strike], 1800, true);
        meter.Observe([Critical, Strike, Burn], 2000, true);
        meter.Observe([Critical, Strike, Burn], 3000, false);
        Assert.Equal(3, meter.Hits);
        Assert.Equal(new DamageReading(4053, 465, 2000, false), meter.Read(8000));
        Assert.False(meter.Uncertain);
    }

    [Fact]
    public void Rejects_incoming_heals_self_damage_and_malformed_amounts()
    {
        var meter = new CombatLogMeter();
        meter.Observe([], 1, null);
        meter.Observe([
            "Golem hits you for 999 using Kick.",
            "You heal Soldier for 500 using Heal.",
            "You hit yourself for 700 using Kick.",
            "Player: You hit Golem for 456 using Fake.",
            "You hit Golem for 1,2 using Kick.",
            "You hit Golem for 0 using Kick.",
            "You hit Golem for 1111111 using Kick.",
            "You hit Golem for 13O using Kick.",
            "[10:32 PM] You glance Golem for 345 using Burning Speed.",
            "You steal life from Golem for 2 345 damage using Mug.",
            "You hit Standard Kitty Golem for 700",
            "using Bleeding."
        ], 300, null);
        Assert.Equal(3, meter.Hits);
        Assert.Equal(2690, meter.Read(400).Strike);
        Assert.Equal(700, meter.Read(400).Condition);
    }

    [Fact]
    public void Identical_hits_are_counted_when_new_rows_appear_but_not_when_ocr_fluctuates()
    {
        var meter = new CombatLogMeter();
        meter.Observe([], 0, null);
        meter.Observe([Strike, Strike], 200, null);
        meter.Observe([Strike, Strike, Burn], 400, null);
        meter.Observe([Strike], 500, null);
        meter.Observe([], 600, null);
        meter.Observe([Strike, Strike, Burn], 700, null);
        Assert.Equal(3, meter.Hits);
        meter.Observe([Critical], 800, null);
        Assert.True(meter.Uncertain);
        Assert.Equal(3, meter.Hits);
        meter.Observe([Critical, Burn], 1000, null);
        Assert.Equal(4, meter.Hits);
        meter.Observe([], 7000, null);
        Assert.False(meter.Read(7000).InCombat);
        Assert.Equal(800, meter.Read(7000).DurationMs);
    }

    [Fact]
    public void Pausing_and_reset_require_a_fresh_baseline()
    {
        var meter = new CombatLogMeter();
        meter.Observe([], 0, false);
        meter.Observe([Strike], 100, true);
        meter.Pause(1500);
        meter.Observe([Critical, Burn], 3000, true);
        Assert.Equal(1254, meter.Read(3000).Total);
        Assert.True(meter.Uncertain);
        meter.Observe([Critical, Burn, Strike], 4000, true);
        Assert.Equal(1, meter.Hits);
        meter.Reset();
        meter.Observe([Strike, Burn], 5000, true);
        Assert.Equal(default, meter.Read(5200));
        Assert.Equal(0, meter.Hits);
    }

    [Fact]
    public void New_combat_uses_the_flag_for_duration_and_does_not_mix_old_fights()
    {
        var meter = new CombatLogMeter();
        meter.Observe([], 0, false);
        meter.Observe([Strike], 1000, true);
        meter.Observe([Strike], 9000, true);
        Assert.Equal(8000, meter.Read(9000).DurationMs);
        meter.Observe([Strike], 10000, false);
        meter.Observe([Strike, Burn], 11000, true);
        meter.Observe([Strike, Burn], 13000, false);
        Assert.Equal(new DamageReading(0, 465, 2000, false), meter.Read(14000));
    }
}
