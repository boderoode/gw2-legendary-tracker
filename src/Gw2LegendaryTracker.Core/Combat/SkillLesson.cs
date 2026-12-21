namespace Gw2LegendaryTracker.Core.Combat;

public sealed record SkillLesson(string Description, string Facts, string? Field, string? Finisher, bool BreaksStun)
{
    public static string Tip(PracticeStep step, SkillLesson? lesson)
    {
        ArgumentNullException.ThrowIfNull(step);
        var tip = step.Id switch
        {
            76806 => "Look for barrier on the enemy. Obliterate can destroy it before your next hit.",
            77103 => "Line up all three discs. Hitting one enemy with all three immobilizes it. Try firing through a fire field to trigger Burning.",
            77163 => "Thorns breaks stun and reacts to incoming hits. Consider holding it when you expect a stun.",
            76642 or 76651 => "Evolve uses the strain effects of your equipped morphs. Review those three choices together.",
            76530 => "The pull happens after the fuse. Place it ahead of a group or a breakbar window.",
            5823 => "Stay close enough for the pulses to hit. Follow with a projectile finisher through the fire field to try for extra Burning.",
            44364 => "Open your damage tome. Chapters replace weapon skills and spend pages shared with your healing and defensive tomes.",
            41258 or 40635 or 40015 or 42898 => "This is a Tome of Justice chapter. Use its numbered slot while the tome is open. Leave pages for support if a mechanic is coming.",
            41380 => "Stowing returns to your weapon bar. Check the icons before using the next numbered skill.",
            46148 or 45082 or 42924 => "Flame Rush and Flame Surge use the same mantra slot. The final charge is stronger, but you will have to prepare the mantra again.",
            40915 or 42983 => "Use this near your subgroup. Check allied Quickness in the archive as well as your own coverage.",
            71817 or 71818 => "This is the pistol 5 charge sequence. A logged release belongs to the charge, so check the skill state before pressing again.",
            _ => null
        };
        if (tip != null) return tip;
        if (step.Slot == "Conditional") return "This guide step depends on the situation. Check the original guide before repeating it.";
        if (step.Slot == "Swap") return "Check the bar after swapping. The same key may now trigger a different skill.";
        if (step.Auto) return "This is an auto-attack. Check where its attack chain ends before starting the next skill.";
        if (lesson?.BreaksStun == true) return "This breaks stun on you. It does not by itself damage an enemy breakbar.";
        if (lesson?.Field != null) return "This creates a combo field. Follow it with a finisher while the field is active.";
        if (lesson?.Finisher != null) return "Look for an active combo field when using this finisher. The field type determines the extra effect.";
        return "";
    }

    public static string ResolveSlot(int id, string slot) => id switch
    {
        41258 => "Weapon_1",
        40635 => "Weapon_2",
        42449 => "Weapon_3",
        40015 => "Weapon_4",
        42898 or 71818 => "Weapon_5",
        _ => slot
    };
}
