using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class WeaponBarTests
{
    [Fact]
    public void Guard_both_hands_and_wait_for_two_observations()
    {
        var bar = WeaponBar.Resolve([new("Axe", 1, 45047, .93, .31), new("Axe", 2, 40624, .93, .29),
            new("Axe", 3, 45402, .90, .25), new("Torch", 4, 9104, .74, .43), new("Torch", 5, 9088, .91, .35)]);
        Assert.Equal("Axe / Torch", bar.Label);
        var pistols = new WeaponBar("Pistol", "Pistol");
        var shot = new PracticeStep(71817, "Jurisdiction", 0, "Weapon_5");
        Assert.Equal("Switch to Pistol", bar.Requirement(shot));
        Assert.Null(pistols.ConfirmWith(pistols).Requirement(shot));
        Assert.NotNull(pistols.ConfirmWith(bar).Requirement(shot));
        Assert.NotNull(new WeaponBar("Pistol", "Torch").Requirement(shot));
        Assert.True(pistols.Completes(bar, new(-1, "Weapon swap", 0, "Swap")));
        Assert.False(bar.Completes(bar, new(-1, "Weapon swap", 0, "Swap")));
    }

    [Fact]
    public void Tome_and_kit_actions_require_their_own_bar()
    {
        var bar = new WeaponBar("Axe", "Torch");
        var tome = new WeaponBar(WeaponBar.Justice, WeaponBar.Justice);
        var chapter = new PracticeStep(40635, "Igniting Burst", 0, "Weapon_2");
        Assert.Equal("Open Tome of Justice", bar.Requirement(chapter));
        Assert.Null(tome.Requirement(chapter));
        Assert.True(tome.Completes(bar, new(44364, "Tome of Justice", 0)));
        Assert.True(bar.Completes(tome, new(41380, "Stow Tome", 0)));
        Assert.Equal("Equip Bomb Kit", bar.Requirement(new(5823, "Fire Bomb", 0)));
        Assert.NotNull(new WeaponBar("Dagger", "Pistol").Requirement(new(13006, "Death Blossom", 0)));
    }

    [Fact]
    public void Uncertain_icons_do_not_confirm_a_weapon_or_advance_timed_playback()
    {
        Assert.Equal(WeaponBar.Unknown, WeaponBar.Resolve([new("Torch", 4, 9104, .92, .01)]));
        Assert.Null(WeaponIndex.Identify("Guardian", 2, new byte[52 * 52 * 4], 52, false));
        var clock = new PracticeClock([new(1, "A", 0), new(2, "B", 300)], 0, 1, 200);
        clock.Play(100);
        clock.WaitingForWeapon = true;
        clock.Tick(5000);
        Assert.Equal(0, clock.Index);
        clock.WaitingForWeapon = false;
        clock.Tick(5300);
        Assert.Equal(1, clock.Index);
    }
}
