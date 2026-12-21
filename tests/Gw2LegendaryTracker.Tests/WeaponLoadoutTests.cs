using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;
using Gw2LegendaryTracker.Infrastructure.Gw2;

namespace Gw2LegendaryTracker.Tests;

public sealed class WeaponLoadoutTests
{
    [Fact]
    public void Catalog_recovers_missing_slots_and_filters_other_professions()
    {
        var bar = new WeaponBar("Axe", "Torch");
        var skills = WeaponIndex.ForBar("Guardian", bar).ToArray();
        Assert.Equal([1, 2, 3, 4, 5], skills.Select(s => s.Slot).Distinct());
        Assert.Contains(skills, s => s.Name == "Zealot's Fire" && s.Slot == 4);
        var library = new PracticeLibrary();
        var plan = new PracticePlan("Firebrand", "Report", [], []);
        library.HudKeys["2"] = "M4";
        var step = new PracticeStep(40624, "Skill #40624", 0);
        Assert.Equal("2", library.HudSlot(plan, step));
        Assert.Equal("M4", library.Key(plan, step));
        Assert.Equal("Weapon_2", SkillLesson.ResolveSlot(step.Id, "Weapon_4"));
        var other = WeaponIndex.ForBar("Warrior", bar).First();
        var filtered = new WeaponLoadout(bar).Filter([step, new(other.Id, other.Name, 200)], "Guardian");
        Assert.Equal(step, Assert.Single(filtered.Steps));
    }

    [Fact]
    public void Equipment_disambiguates_dual_skills_and_preserves_unknown_sets_and_tomes()
    {
        var dd = new WeaponBar("Dagger", "Dagger");
        var dp = new WeaponBar("Dagger", "Pistol");
        var gear = new WeaponLoadout(dd, dp);
        Assert.Equal(13006, Assert.Single(WeaponIndex.ForBar("Thief", dd), s => s.Slot == 3).Id);
        Assert.Equal(13040, Assert.Single(WeaponIndex.ForBar("Thief", dp), s => s.Slot == 3).Id);
        Assert.Equal(WeaponBar.Unknown, WeaponBar.Resolve([], gear));
        Assert.Null(WeaponBar.Resolve([new("Dagger", 1, 13004, .94, .29)], gear).Off);
        Assert.Equal(dp, WeaponBar.Resolve([new("Dagger", 3, 13040, .9, .18)], gear));
        Assert.Equal(dd, WeaponBar.Resolve([new("Dagger", 3, 13006, .9, .18)], gear));
        var guardian = new WeaponLoadout(new("Axe", "Torch"), new("Sword", "Shield"));
        Assert.Equal(guardian.First, WeaponBar.Resolve([new("Torch", 4, 9104, .94, .24)], guardian));
        Assert.Equal(WeaponBar.Justice, WeaponBar.Resolve([new(WeaponBar.Justice, 1, 41258, .92, .3),
            new(WeaponBar.Justice, 2, 40635, .89, .2)], guardian).Main);
    }

    [Fact]
    public void Axe_torch_keeps_shared_and_tome_steps_without_pistol_delays_or_swaps()
    {
        PracticeStep[] steps = [new(71817,"Jurisdiction",0,"Weapon_5"), new(71818,"Release",600,"Weapon_5"),
            new(9187,"Purging Flames",850,"Utility"), new(71987,"Pistol",1600,"Weapon_3"),
            new(-1,"Swap",4100,"Swap"), new(40624,"Axe",4400,"Weapon_2"), new(9104,"Torch",4600,"Weapon_4"),
            new(44364,"Tome",4900,"Profession_1"), new(40635,"Chapter",5400,"Weapon_2")];
        var bar = new WeaponBar("Axe","Torch");
        var adapted = new WeaponLoadout(bar).Filter(steps);
        Assert.Equal([9187,40624,9104,44364,40635], adapted.Steps.Select(s => s.Id));
        Assert.Equal([0,300,500,800,1300], adapted.Steps.Select(s => s.TimeMs));
        Assert.Equal([2,5,6,7,8], adapted.SourceIndices);
        var both = new WeaponLoadout(bar, new("Pistol","Pistol")).Filter(steps);
        Assert.Equal(steps, both.Steps);
    }

    [Fact]
    public void Weapon_pair_must_fit_one_set_and_empty_slots_share_only_one_handed_weapons()
    {
        var gear = WeaponLoadout.FromSlots("Dagger","Pistol","Sword","Dagger")!;
        Assert.Empty(gear.Filter([new(13006,"Death Blossom",0,"Weapon_3")]).Steps);
        var shared = WeaponLoadout.FromSlots("Axe","Torch","Sword",null)!;
        Assert.Equal(new WeaponBar("Sword","Torch"), shared.Second);
        Assert.Equal(new WeaponBar("Staff","Staff"), WeaponLoadout.FromSlots("Axe","Torch","Staff",null)!.Second);
        Assert.Null(WeaponLoadout.FromSlots(null,null,null,null));
        Assert.Empty(shared.Filter([new(71817,"Pistol",0,"Weapon_5")]).Steps);
        Assert.Single(shared.Filter([new(5823,"Bomb",0,"Weapon_2")]).Steps);
    }

    [Fact]
    public async Task Active_equipment_uses_only_land_slots_and_public_item_lookup()
    {
        using var handler = new StubHandler(r => r.RequestUri!.AbsolutePath.EndsWith("/active",StringComparison.Ordinal)
            ? StubHandler.Json("""
            {"is_active":true,"equipment":[{"slot":"WeaponA1","id":13},{"slot":"WeaponA2","id":4},
              {"slot":"WeaponB1","id":98},{"slot":"WeaponB2","id":98},{"slot":"WeaponAquaticA","id":2},{"slot":"Helm","id":9}]}
            """)
            : StubHandler.Json("""
            [{"id":4,"type":"Weapon","details":{"type":"Torch"}},{"id":98,"type":"Weapon","details":{"type":"Pistol"}},
             {"id":13,"type":"Weapon","details":{"type":"Axe"}}]
            """));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.guildwars2.com/") };
        var gear = await new Gw2ApiClient(http).GetEquippedWeaponsAsync(TestData.Key,"My Name");
        Assert.Equal(new WeaponLoadout(new("Axe","Torch"),new("Pistol","Pistol")),gear);
        Assert.Equal("/v2/characters/My%20Name/equipmenttabs/active",handler.Requests[0].RequestUri!.PathAndQuery);
        Assert.Equal(TestData.Key,handler.Requests[0].Headers.Authorization?.Parameter);
        Assert.Equal("/v2/items?ids=4,13,98&lang=en",handler.Requests[1].RequestUri!.PathAndQuery);
        Assert.Null(handler.Requests[1].Headers.Authorization);
    }
}
