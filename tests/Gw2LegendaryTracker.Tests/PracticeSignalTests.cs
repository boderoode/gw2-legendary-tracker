using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class PracticeSignalTests
{
    [Fact]
    public void Follow_never_runs_on_the_clock_and_can_finish_repeat_or_resume_timed()
    {
        var clock = new PracticeClock([new(1,"A",0), new(2,"B",300)], 0, 1, 200) { Follow = true };
        clock.Play(100);
        clock.Tick(5000);
        Assert.Equal(0, clock.Index);
        clock.Advance(5050);
        Assert.Equal(1, clock.Index);
        clock.Pause(9000);
        Assert.False(clock.Finished);
        clock.Loop = true;
        clock.Advance(9100);
        Assert.Equal(0, clock.Index);
        Assert.False(clock.Playing);
        clock.Loop = false;
        clock.Play(9200);
        clock.Advance(9300);
        clock.Advance(9400);
        Assert.True(clock.Finished);
        Assert.False(clock.Playing);
        clock.Follow = false;
        clock.Play(9500);
        clock.Tick(9800);
        Assert.Equal(1, clock.Index);
    }

    [Fact]
    public void A_confirmed_new_cooldown_advances_once_and_an_ocr_gap_does_not_rearm_it()
    {
        var signals = new PracticeSignals();
        var hud = new HudCooldowns();
        long Read(string? raw, long t, string slot = "7")
        {
            hud.Observe(slot, raw, t);
            return signals.Observe(slot, raw, hud.Get(slot, t), t);
        }
        Assert.Equal(0, Read("20", 100));
        Assert.Equal(0, Read("19", 300));
        Assert.Equal(0, Read(null, 300, "F1"));
        Assert.Equal(0, Read(null, 500, "F1"));
        Assert.Equal(0, Read("10", 700, "F1"));
        Assert.Equal(700, Read("10", 900, "F1"));
        Assert.Equal(0, Read("9", 1100, "F1"));
        Assert.Equal(0, Read(null, 1300, "F1"));
        Assert.Equal(0, Read(null, 1500, "F1"));
        Assert.Equal(0, Read("8", 1700, "F1"));
        Assert.Equal(0, Read("8", 1900, "F1"));
        Assert.Equal(0, Read(null, 2100, "F1"));
        Assert.Equal(0, Read(null, 2300, "F1"));
        Assert.Equal(0, Read("6", 4000, "F1"));
        Assert.Equal(0, Read("6", 4200, "F1"));
    }

    [Fact]
    public void Hits_require_exact_skill_and_a_fresh_burst_after_the_active_step()
    {
        var hits = new PracticeStrikes();
        hits.Record(44364, 1000);
        Assert.False(hits.Matches(44365, 900, 1100));
        Assert.True(hits.Matches(44364, 900, 1100));
        hits.Record(44364, 1200);
        Assert.False(hits.Matches(44364, 1100, 1300));
        Assert.False(hits.Matches(44364, 900, 3000));
        hits.Record(44364, 3100);
        Assert.True(hits.Matches(44364, 3000, 3150));
        Assert.False(hits.Matches(-1, 0, 3150));
    }
}
