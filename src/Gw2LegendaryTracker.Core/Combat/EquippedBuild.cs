namespace Gw2LegendaryTracker.Core.Combat;

public sealed record EquippedBuild(string Profession, int Specialization, int Heal, int[] Utilities, int Elite, int[] Traits)
{
    public bool Matches(GameProfession? player) => player != null && player.Profession == Profession &&
        player.SpecializationId == Specialization;

    public bool AppliesTo(PracticePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (Utilities.Length != 3 || plan.Utilities.Length != 3 || !Utilities.All(id => id > 0) ||
            Utilities.Distinct().Count() != 3) return false;
        return Utilities.All(id => plan.Utilities.Any(skill => skill.Id == id));
    }
}
