using System.Text.Json;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class PracticeTests
{
    [Fact]
    public void Paced_firebrand_opener_preserves_both_simultaneous_actions_and_resumes_on_chapter()
    {
        PracticeStep[] steps = [new(9187, "Purging Flames", 0), new(45082, "Flame Rush", 82),
            new(40624, "Symbol of Vengeance", 524), new(45082, "Flame Rush", 682),
            new(9104, "Zealot's Flame", 682), new(44364, "Tome of Justice", 919),
            new(40635, "Igniting Burst", 1324), new(42924, "Flame Surge", 1642)];
        var plan = new PracticePlan("Firebrand", "Report", steps, [])
        {
            Utilities = [steps[0], new(46148, "Mantra of Flame", 0) { FlipSkill = 45082 }, new(9151, "Signet", 0)]
        };
        var library = new PracticeLibrary();
        Assert.Equal(["7", "8", "2", "8", "4", "F1", "2", "8"], steps.Select(s => library.Key(plan, s)));
        var clock = new PracticeClock(steps, 0, 7, 100, paced: true);
        clock.SetSpeed(.75, 0);
        clock.Play(0);
        for (var i = 0; i < 5; i++)
        {
            clock.Tick(i * 800 + 799);
            Assert.Equal(i, clock.Index);
            clock.Tick((i + 1) * 800);
            Assert.Equal(i + 1, clock.Index);
        }
        var axe = new WeaponBar("Axe", "Torch");
        var tome = new WeaponBar(WeaponBar.Justice, WeaponBar.Justice);
        Assert.True(tome.Completes(axe, steps[clock.Index]));
        clock.Advance(4200);
        Assert.Equal(6, clock.Index);
        Assert.False(tome.Completes(axe, steps[clock.Index]));
        Assert.Null(tome.Requirement(steps[clock.Index]));
        clock.Tick(4999);
        Assert.Equal(6, clock.Index);
        clock.Tick(9000);
        Assert.Equal(7, clock.Index);
        Assert.False(clock.Finished);
        library.HudKeys["F1"] = "M4";
        Assert.Equal("M4", library.Key(plan, axe.TomeAction(steps[6])!));
        Assert.Equal("M4", library.Key(plan, tome.TomeAction(steps[2])!));
        Assert.Null(WeaponBar.Unknown.TomeAction(steps[6]));
        Assert.Null(tome.TomeAction(steps[6]));
    }

    [Fact]
    public void Timed_cue_waits_for_existing_recharge_and_ignores_a_fresh_cast()
    {
        var clock = new PracticeClock([new(1, "A", 0), new(2, "B", 300)], 0, 1, 200);
        clock.Play(0);
        clock.ObserveRecharge(true, 0);
        clock.Tick(600);
        clock.ObserveRecharge(true, 600);
        clock.Tick(1200);
        Assert.True(clock.WaitingForRecharge);
        Assert.Equal(0, clock.Index);
        clock.ObserveRecharge(false, 1300);
        clock.ObserveRecharge(true, 1400);
        clock.Tick(1599);
        Assert.Equal(0, clock.Index);
        clock.Tick(1600);
        Assert.Equal(1, clock.Index);
        clock.ObserveRecharge(true, 1600);
        Assert.True(clock.WaitingForRecharge);
        clock.Tick(1600 + HudCooldowns.LifetimeMs + 200);
        Assert.True(clock.Finished);
        Assert.False(clock.WaitingForRecharge);
    }

    [Fact]
    public void Seeking_pausing_and_follow_mode_clear_recharge_waits()
    {
        var clock = new PracticeClock([new(1, "A", 0), new(2, "B", 300)], 0, 1, 200);
        clock.Play(0);
        clock.ObserveRecharge(true, 0);
        clock.Seek(1, 100);
        Assert.False(clock.WaitingForRecharge);
        clock.ObserveRecharge(true, 100);
        clock.Pause(200);
        Assert.False(clock.WaitingForRecharge);
        clock.Follow = true;
        clock.Play(300);
        clock.ObserveRecharge(true, 300);
        Assert.False(clock.WaitingForRecharge);
        clock.Advance(400);
        Assert.True(clock.Finished);
    }

    [Fact]
    public void Pause_speed_seek_and_loop_preserve_the_selected_interval()
    {
        var plan = PracticePlan.Manual("Drill", "F1 | Start | 900\nCtrl+Q | Burst | 700\n4 | End | 300");
        Assert.Equal("Ctrl+Q", plan.Key(plan.Steps[1]));
        var clock = new PracticeClock(plan.Steps, 1, 2, plan.LastDelayMs) { Loop = true };
        clock.Play(100);
        clock.Pause(300);
        clock.Tick(9000);
        Assert.Equal(1, clock.Index);
        clock.Play(9100);
        clock.SetSpeed(0.5, 9300);
        clock.Tick(9899);
        Assert.Equal(1, clock.Index);
        clock.Tick(9900);
        Assert.Equal(2, clock.Index);
        Assert.Equal(1, clock.Next);
        clock.Tick(10500);
        Assert.Equal(1, clock.Index);
        clock.Loop = false;
        clock.Seek(2, 11000);
        clock.Tick(11600);
        Assert.True(clock.Finished);
        Assert.Null(clock.Next);
        clock.Play(12000);
        Assert.Equal(1, clock.Index);
        Assert.Throws<InvalidDataException>(() => PracticePlan.Manual("Bad", "1 | Skill | -1"));
    }

    [Fact]
    public void Reference_skips_precasts_and_procs_and_preserves_cast_order_and_autos()
    {
        const string sample = """
        {"fightName":"Example","phases":[{"name":"Phase 2","start":1000,"end":5000}],
         "players":[{"dpsAll":[{}],"rotation":[
             {"id":5,"skills":[{"castTime":3000},{"castTime":5000}]},
             {"id":6,"skills":[{"castTime":100},{"castTime":1100}]},
             {"id":7,"skills":[{"castTime":1200}]}]}],
         "skillMap":{"s5":{"name":"Burst"},"s6":{"name":"Auto","autoAttack":true},"s7":{"isGearProc":true}}}
        """;
        var plan = new FightReport(JsonSerializer.Deserialize<JsonElement>(sample)).Practice(0, 0);
        Assert.Equal(2, plan.Steps.Length);
        Assert.True(plan.Steps[0].Auto);
        Assert.Equal(100, plan.Steps[0].TimeMs);
        Assert.Equal("Burst", plan.Steps[1].Name);
        Assert.Equal(2000, plan.Steps[1].TimeMs);
    }

    private const string Guide = """
        <h3 id="opener">Start</h3><ol>
        <li><span data-armory-embed="skills" data-armory-ids="123"></span></li>
        <li><span data-armory-embed="skills" data-armory-ids="456"></span> (if available)</li>
        </ol><h3 id="loop">Repeat</h3><ol>
        <li><span data-armory-embed="skills" data-armory-ids="789"></span> x 2</li>
        <li>Weapon Swap</li></ol><h3 id="extras">Extras</h3>
        <ol><li><span data-armory-embed="skills" data-armory-ids="55"></span></li></ol>
        <a href="https://dps.report/abc_golem">Report</a>
        """;

    private sealed class Handler(string bar = "", bool timeout = false) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var response = request.RequestUri!.Host switch
            {
                "dps.report" when timeout => throw new TaskCanceledException(),
                "dps.report" => new HttpResponseMessage((System.Net.HttpStatusCode)530),
                "snowcrows.com" => new HttpResponseMessage { Content = new StringContent(bar + Guide) },
                "api.guildwars2.com" => new HttpResponseMessage { Content = new StringContent(
                    """[{"id":123,"name":"Flash","slot":"Utility","flip_skill":88},{"id":789,"name":"Hit","slot":"Weapon_4"},{"id":1,"slot":"Heal","toolbelt_skill":29772},{"id":2,"slot":"Utility"},{"id":3,"slot":"Utility"},{"id":4,"slot":"Elite"}]""") },
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task Unavailable_benchmark_falls_back_to_sections_without_guessing_utility_or_choices()
    {
        using var client = new HttpClient(new Handler());
        var plans = await GuidePractice.ImportAsync(new CombatArchive("unused"), client, PracticeLibrary.Trials[0].Guide, default);
        Assert.Equal(2, plans.Length);
        Assert.Equal("Flash", plans[0].Steps[0].Name);
        Assert.Empty(plans[0].Steps[0].DefaultKey);
        Assert.Equal("Conditional", plans[0].Steps[1].Slot);
        Assert.Equal(3, plans[1].Steps.Length);
        Assert.Equal("4", plans[1].Steps[1].DefaultKey);
        Assert.Equal("Swap", plans[1].Steps[2].Slot);
        Assert.Throws<InvalidDataException>(() => GuidePractice.Read(Guide, "https://snowcrows.com.invalid/builds/test"));
    }

    [Fact]
    public async Task Amalgam_maps_heal_and_guide_morphs_and_saves_swaps_across_sections()
    {
        const string bar = """
            <div data-armory-embed="skills" data-armory-ids="1,123,2,3,4"></div>
            <div>Morphs</div><div><p>
            <span data-armory-embed="skills" data-armory-ids="76806"></span>
            <span data-armory-embed="skills" data-armory-ids="77103"></span>
            <span data-armory-embed="skills" data-armory-ids="77163"></span></p></div>
            """;
        using var client = new HttpClient(new Handler(bar));
        var link = PracticeLibrary.Trials[0].Guide;
        var plans = await GuidePractice.ImportAsync(new CombatArchive("unused"), client, link, default);
        var library = new PracticeLibrary();
        foreach (var plan in plans) library.Add(plan);
        var opener = plans[0];
        var loop = plans[1];
        PracticeStep Step(int id) => new(id, "Test", 0);
        Assert.Equal("F1", library.Key(opener, Step(29772)));
        Assert.Equal("F2", library.Key(opener, Step(76806)));
        Assert.Equal("F3", library.Key(opener, Step(77103)));
        Assert.Equal("F4", library.Key(opener, Step(77163)));
        Assert.Equal("F5", library.Key(opener, Step(76642)));
        Assert.Empty(library.Key(opener, Step(76798)));
        Assert.Throws<ArgumentOutOfRangeException>(() => library.AssignProfession(opener, 76806, 1));
        library.ProfessionKeys[3] = "Shift+Q";
        loop.Bindings[77163] = "Old";
        library.AssignProfession(opener, 76806, 4);
        Assert.Equal("F2", library.Key(loop, Step(77163)));
        Assert.Equal("Shift+Q", library.Key(loop, Step(76806)));
        var path = Path.GetTempFileName();
        try
        {
            library.Save(path);
            var loaded = PracticeLibrary.Load(path);
            Assert.Equal("Shift+Q", loaded.Key(loaded.Plans[0], Step(76806)));
            loaded.ResetProfession(loaded.Plans[0]);
            Assert.Equal("F2", loaded.Key(loaded.Plans[1], Step(76806)));
        }
        finally { File.Delete(path); }
        using var ambiguous = new HttpClient(new Handler(bar + bar));
        var other = await GuidePractice.ImportAsync(new CombatArchive("unused"), ambiguous, link, default);
        Assert.Empty(other[0].Morphs);
    }

    [Fact]
    public void Multiple_skills_share_a_profession_key_and_overrides_are_build_specific()
    {
        var lib = new PracticeLibrary();
        var plan = new PracticePlan("First", "Report", [], []);
        var other = plan with { Title = "Second" };
        var offense = new PracticeStep(76582, "Guitar", 0, "Profession_2");
        var defense = new PracticeStep(76816, "Shield", 0, "Weapon_1");
        var decoy = new PracticeStep(76674, "Decoy", 0, "Profession_2");
        lib.ProfessionKeys[2] = "Mouse 4";
        Assert.Equal("F2", lib.Key(plan, offense));
        Assert.Equal("Mouse 4", lib.Key(plan, defense));
        Assert.Equal("Mouse 4", lib.Key(plan, decoy));
        lib.AssignProfession(plan, defense.Id, 6);
        Assert.Equal("F6", lib.Key(plan, defense));
        Assert.Equal("Mouse 4", lib.Key(other, defense));
        Assert.Equal("F7", lib.Key(plan, new PracticeStep(222, "Pet", 0, "Profession_7")));
        lib.AssignProfession(plan, defense.Id, 0);
        Assert.Equal("Mouse 4", lib.Key(plan, defense));
    }

    [Fact]
    public async Task Benchmark_timeout_keeps_the_guide_but_respects_user_cancellation()
    {
        using var client = new HttpClient(new Handler(timeout: true));
        var guide = PracticeLibrary.Trials[0].Guide;
        var store = new CombatArchive("unused");
        var plans = await GuidePractice.ImportAsync(store, client, guide, default);
        Assert.Equal("Guide opener", plans[0].Source);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            GuidePractice.ImportAsync(store, client, guide, new CancellationToken(true)));
    }

    [Fact]
    public async Task Verified_bar_follows_personal_order_and_keys_across_sections()
    {
        const string bar = """<div data-armory-embed="skills" data-armory-ids="1,123,2,3,4"></div>""";
        using var client = new HttpClient(new Handler(bar));
        var plans = await GuidePractice.ImportAsync(new CombatArchive("unused"), client, PracticeLibrary.Trials[0].Guide, default);
        var lib = new PracticeLibrary();
        foreach (var plan in plans) lib.Add(plan);
        var step = plans[0].Steps[0];
        Assert.Equal("7", lib.Key(plans[0], step));
        lib.UtilityKeys[2] = "Shift+Q";
        lib.AssignUtility(plans[1], 2, step.Id);
        Assert.Equal("Shift+Q", lib.Key(plans[0], step));
        Assert.Equal(3, lib.Bar(plans[0])[0]);
        var flip = new PracticeStep(88, "Follow-up", 200, "Utility");
        Assert.Equal("Shift+Q", lib.Key(plans[0], flip));
        var path = Path.GetTempFileName();
        try
        {
            lib.Save(path);
            var restored = PracticeLibrary.Load(path);
            Assert.Equal("Shift+Q", restored.Key(restored.Plans[0], flip));
            Assert.Equal("Shift+Q", restored.Key(restored.Plans[1], step));
        }
        finally { File.Delete(path); }
        plans[0].Bindings[step.Id] = "X";
        Assert.Equal("X", lib.Key(plans[0], step));
        using var ambiguous = new HttpClient(new Handler(bar + bar));
        var other = await GuidePractice.ImportAsync(new CombatArchive("unused"), ambiguous, PracticeLibrary.Trials[1].Guide, default);
        Assert.Empty(lib.Key(other[0], step));
    }

    [Fact]
    public void Review_uses_median_and_only_repeats_measured_patterns()
    {
        var now = new PullSample("Today", "Success", "1m", 18000, 85, 75, 1);
        var review = PullSample.Compare(now, [now with { Dps = 10000, Alacrity = null }, now with { Dps = 20000 }]);
        Assert.Equal(3000, review.Value);
        Assert.Contains("Quickness", review.Detail);
        Assert.DoesNotContain("Alacrity", review.Detail);
        Assert.Contains("Gaps", review.Detail);
    }

    [Fact]
    public void Weapon_and_role_filters_apply_together()
    {
        var lib = new PracticeLibrary { PreferredWeapon = "Spear", PreferredRole = "Quickness DPS" };
        Assert.Equal("Condition Quickness Conduit", Assert.Single(lib.Matches()).Name);
    }

    [Fact]
    public void Personal_bindings_and_enjoyment_survive_offline_reload()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "practice.json");
            var library = PracticeLibrary.Load(path);
            var plan = GuidePractice.Read(Guide, PracticeLibrary.Trials[0].Guide)[0];
            plan.Bindings[123] = "Mouse 4";
            library.Add(plan);
            library.Favorite = "Condition Amalgam";
            library.Ratings[library.Favorite] = new(3, 5, 4, 5, "Fast");
            library.Save(path);
            var second = PracticeLibrary.Load(path);
            second.Add(GuidePractice.Read(Guide, PracticeLibrary.Trials[0].Guide)[0]);
            Assert.Equal("Mouse 4", Assert.Single(second.Plans).Bindings[123]);
            Assert.Equal(5, second.Ratings[second.Favorite!].Again);
        }
        finally { folder.Delete(true); }
    }
}
