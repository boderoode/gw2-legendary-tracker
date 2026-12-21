namespace Gw2LegendaryTracker.Core.Combat;

public sealed record GameProfession(int ProfessionId, int SpecializationId, int InterfaceSize, uint ProcessId, bool MapOpen)
{
    public bool Mounted { get; init; }

    private static readonly string[] Names = ["", "Guardian", "Warrior", "Engineer", "Ranger", "Thief",
        "Elementalist", "Mesmer", "Necromancer", "Revenant"];

    // Public v2/specializations IDs. The third trait line can also be a core specialization.
    private static readonly Dictionary<int, (int Profession, string Name)> Elite = new()
    {
        [27]=(1,"Dragonhunter"), [62]=(1,"Firebrand"), [65]=(1,"Willbender"), [81]=(1,"Luminary"),
        [18]=(2,"Berserker"), [61]=(2,"Spellbreaker"), [68]=(2,"Bladesworn"), [74]=(2,"Paragon"),
        [43]=(3,"Scrapper"), [57]=(3,"Holosmith"), [70]=(3,"Mechanist"), [75]=(3,"Amalgam"),
        [5]=(4,"Druid"), [55]=(4,"Soulbeast"), [72]=(4,"Untamed"), [78]=(4,"Galeshot"),
        [7]=(5,"Daredevil"), [58]=(5,"Deadeye"), [71]=(5,"Specter"), [77]=(5,"Antiquary"),
        [48]=(6,"Tempest"), [56]=(6,"Weaver"), [67]=(6,"Catalyst"), [80]=(6,"Evoker"),
        [40]=(7,"Chronomancer"), [59]=(7,"Mirage"), [66]=(7,"Virtuoso"), [73]=(7,"Troubadour"),
        [34]=(8,"Reaper"), [60]=(8,"Scourge"), [64]=(8,"Harbinger"), [76]=(8,"Ritualist"),
        [52]=(9,"Herald"), [63]=(9,"Renegade"), [69]=(9,"Vindicator"), [79]=(9,"Conduit")
    };

    public string Profession => ProfessionId is >= 1 and <= 9 ? Names[ProfessionId] : "Unknown";
    public string Name => Elite.TryGetValue(SpecializationId, out var item) && item.Profession == ProfessionId ? item.Name : Profession;
    public int SlotLimit => ProfessionId switch
    {
        1 when SpecializationId is 27 or 62 or 65 => 3,
        3 when SpecializationId == 75 => 5,
        5 when SpecializationId == 77 => 3,
        8 when SpecializationId is 34 or 64 => 1,
        _ => 7
    };

    public bool? Matches(string? guide)
    {
        if (!Uri.TryCreate(guide, UriKind.Absolute, out var uri) || uri.Host != "snowcrows.com") return null;
        var parts = uri.AbsolutePath.Trim('/').Split('/');
        if (parts.Length < 4 || parts[0] != "builds" || !Names.Contains(parts[^2], StringComparer.OrdinalIgnoreCase)) return null;
        if (!Profession.Equals(parts[^2], StringComparison.OrdinalIgnoreCase)) return false;
        var names = parts[^1].Split('-');
        foreach (var spec in Elite.Values)
            if (spec.Profession == ProfessionId && names.Contains(spec.Name, StringComparer.OrdinalIgnoreCase))
                return spec.Name == Name;
        return null;
    }
}
