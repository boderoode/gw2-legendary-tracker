namespace Gw2LegendaryTracker.Core.Combat;

public sealed record ProfessionDrill(string Topic, string Explanation, string Exercise, string Check, string Answer)
{
    public static ProfessionDrill For(GameProfession player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.Name switch
        {
            "Firebrand" => new("How tomes share pages",
                "F1 opens Justice for damage, F2 opens Resolve for recovery and F3 opens Courage for protection. Chapters replace your weapon skills. All three tomes draw from the same pages.",
                "At a training target, open Justice and use chapter 2. Stow the tome, then open Resolve. Watch the page indicators before casting again.",
                "Does opening Resolve refill the pages you spent on Justice?",
                "No. Pages recover over time. Save some before a mechanic where you plan to help your group."),
            "Amalgam" => new("What changes when you swap morphs?",
                "F1 comes from your heal. F2–F4 hold three morphs of your choice. Each has an activation and a strain effect. F5 is Evolve.",
                "Read the strain effects of your three equipped morphs. Use Evolve, change one morph out of combat and try again.",
                "Does swapping two equipped morphs change the set of strain effects?",
                "No. It changes their keys. Replacing a morph with a different one changes the set Evolve uses by default."),
            "Antiquary" => new("Respond to the artifact draw",
                "Skritt Swipe gives you an offensive and a defensive artifact. The tools available on the next draw can differ from a recorded rotation.",
                "Use Skritt Swipe on a target. Name the effect of F2 and F3 before choosing one. Repeat for a different pair.",
                "Should you wait for the exact artifact in the benchmark?",
                "No. Choose from your actual draw. Look for an opportunity to use defense if the next mechanic threatens you."),
            _ => Basics(player.Profession)
        };
    }

    private static ProfessionDrill Basics(string profession) => profession switch
    {
        "Guardian" => new("Passive and active virtues", "A virtue can have a passive benefit and an active effect. Your specialization can change both.",
            "Read one virtue, activate it, and check its icon and tooltip again.", "What changes after activation?",
            "Look for a passive effect you may lose while it recharges. Check your selected traits for exceptions."),
        "Warrior" => new("Build toward a burst", "Warrior attacks build adrenaline. Your specialization determines how you can spend it.",
            "Attack a training target and watch the resource bar during a burst.", "Why might a burst be unavailable even with no cooldown?",
            "Check your resource bar, weapon and current profession state before changing the rotation."),
        "Engineer" => new("Recognize your active kit", "An engineering kit replaces your weapon skills while equipped.",
            "Equip a kit and inspect skill 2. Stow the kit and inspect the same slot.", "Is slot 2 always the same attack?",
            "No. Match the skill icon to the active kit before relying on a number in the practice strip."),
        "Ranger" => new("Use a pet skill deliberately", "Your pet and specialization affect the profession actions above the weapon bar.",
            "Look up your active pet's special skill. Try to use it at the moment it would help most.",
            "Can the same key have a different effect with another pet?", "Yes. Check the new skill, its range and its target before your next pull."),
        "Thief" => new("Budget initiative", "Most thief weapon attacks share initiative. Spending it on one action leaves less for others.",
            "Spend initiative on a weapon skill, swap weapons and inspect the available resource.", "Does swapping normally refill the bar?",
            "No. The resource is shared. Check your traits for bonuses on swap and leave room for a recovery skill."),
        "Elementalist" => new("Know which attunement is active", "Attunements change your available weapon skills.",
            "Compare slot 3 across two attunements, then return to the first.", "Why might the right key produce the wrong effect?",
            "Check attunement and weapon before the key. Specializations can also change the slot."),
        "Mesmer" => new("Check your shatter resource", "Your specialization determines which resource powers your profession skills.",
            "Identify one generator and one spender. Use both and watch the resource indicators.", "What makes a second spender less effective?",
            "You may have spent your resource on the first action. Check the indicators before the next shatter."),
        "Necromancer" => new("Spend life force with a purpose", "Necromancer mechanics use life force. The way you spend it depends on your specialization.",
            "Read your profession skills. Find one that costs life force and one skill that generates it.",
            "Why can an available key still fail?", "Inspect the life force cost and current amount, then look for an opportunity to generate more."),
        _ => new("Balance energy and upkeep", "Revenant skills consume energy. Upkeep affects the rate at which it changes.",
            "Activate an upkeep skill and watch the energy bar. Turn it off before your next expensive skill.",
            "What can prevent a skill with no remaining cooldown?", "Check your energy. Reduce upkeep or plan a legend swap before the next expensive action.")
    };
}
