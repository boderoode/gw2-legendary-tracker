using System.Net.Http.Json;
using System.Text.Json;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

public sealed record SkillCue(HudIcon Icon, string Key, string Name, string Tip, decimal? Seconds);

public sealed record BuildTrial(string Name, string Equipment, string Question, string Guide)
{
    public IEnumerable<string> Weapons => Equipment.Split('·')[1].Split([' ', '/', '+'], StringSplitOptions.RemoveEmptyEntries);
    public string Role => Equipment.Split('·')[^1].Trim();
}
public sealed record TrialRating(int Timing, int Movement, int Recovery, int Again, string Note);

public sealed partial class PracticeLibrary
{
    public static IReadOnlyList<BuildTrial> Trials { get; } =
    [
        new("Condition Amalgam", "Engineer · Spear · Condition DPS", "Do you enjoy the pace after a dodge, or does restarting the sequence feel complicated?",
            "https://snowcrows.com/builds/raids/engineer/condition-amalgam-steamshrieker-spear"),
        new("Condition Quickness Conduit", "Revenant · Spear / Mace + Axe · Quickness DPS", "Does timing stance swaps feel rewarding while you move and support your group?",
            "https://snowcrows.com/builds/raids/revenant/condition-quickness-conduit-spear-mace-axe"),
        new("Condition Antiquary", "Thief · Dagger · Condition DPS", "How quickly can you return to your rhythm when a different relic appears?",
            "https://snowcrows.com/builds/raids/thief/condition-antiquary-dagger-only"),
        new("Power Willbender", "Guardian · Spear / Greatsword · Power DPS", "Do movement skills help you stay on target or pull you out of position?",
            "https://snowcrows.com/builds/raids/guardian/power-willbender-spear-greatsword"),
        new("Power Berserker", "Warrior · Spear / Greatsword · Power DPS", "Can you keep the burst rhythm while reacting to mechanics?",
            "https://snowcrows.com/builds/raids/warrior/power-berserker-tactics-spear-greatsword"),
        new("Power Evoker", "Elementalist · Scepter / Dagger · Power DPS", "Do the changing skill sets stay enjoyable after a movement mechanic?",
            "https://snowcrows.com/builds/raids/elementalist/power-evoker-scepter-dagger"),
        new("Power Soulbeast", "Ranger · Hammer / Axe + Axe · Power DPS", "Do weapon changes and your burst sequence feel comfortable together?",
            "https://snowcrows.com/builds/raids/ranger/power-soulbeast-hammer-axe-axe"),
        new("Condition Virtuoso", "Mesmer · Dagger / Sword / Focus · Condition DPS", "Do you like building and spending blades during movement?",
            "https://snowcrows.com/builds/raids/mesmer/condition-virtuoso-dagger-sword-focus"),
        new("Power Reaper", "Necromancer · Greatsword / Sword + Sword · Power DPS", "Do the shroud windows keep you engaged during a familiar fight?",
            "https://snowcrows.com/builds/raids/necromancer/power-reaper-greatsword-sword-sword"),
        new("Condition Firebrand", "Guardian · Axe / Torch + Pistol / Pistol · Condition DPS", "Do you enjoy spending pages for damage while holding some in reserve for emergencies?",
            "https://snowcrows.com/builds/raids/guardian/condition-firebrand-axe-torch-pistol-pistol"),
        new("Condition Quickness Firebrand", "Guardian · Axe / Torch + Pistol / Pistol · Quickness DPS", "Can you keep Quickness on nearby allies while moving between your weapon and tome skills?",
            "https://snowcrows.com/builds/raids/guardian/condition-quickness-firebrand-axe-torch-pistol-pistol")
    ];

    public List<PracticePlan> Plans { get; init; } = [];
    public Dictionary<string, TrialRating> Ratings { get; init; } = [];
    public string? Favorite { get; set; }
    public bool AutoHud { get; set; } = true;
    public bool WaitForRecharge { get; set; } = true;
    [System.Text.Json.Serialization.JsonIgnore]
    public EquippedBuild? Equipped { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Dictionary<string, string> HudKeys { get; } = [];
    public string SlotKey(string slot, string configured) =>
        configured == slot && HudKeys.TryGetValue(slot, out var label) ? label : configured;
    public string? LastPlan { get; set; }
    public string? PreferredWeapon { get; set; }
    public string? PreferredRole { get; set; }
    public string[] UtilityKeys { get; init; } = ["7", "8", "9"];
    public Dictionary<string, int[]> UtilityBars { get; init; } = [];

    public int[] Bar(PracticePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (UtilityBars.TryGetValue(plan.Guide ?? plan.Title, out var saved)) return saved;
        if (Equipped?.AppliesTo(plan) == true) return Equipped.Utilities.ToArray();
        return plan.Utilities.Length == 3 ? plan.Utilities.Select(s => s.Id).ToArray() : new int[3];
    }

    public bool UtilityConflict(PracticePlan plan, int index)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (index is < 0 or > 2 || Equipped?.Utilities.Length != 3 || plan.Guide == null) return false;
        var id = Bar(plan)[index];
        return id > 0 && Equipped.Utilities[index] > 0 && id != Equipped.Utilities[index];
    }

    public string Key(PracticePlan plan, PracticeStep step)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(step);
        if (plan.Bindings.TryGetValue(step.Id, out var key)) return key;
        var profession = ProfessionSlot(plan, step);
        if (profession > 0) return SlotKey($"F{profession}", ProfessionKeys[profession - 1]);
        if (MorphNames.ContainsKey(step.Id)) return "";
        var index = UtilityIndex(plan, step);
        var slot = HudSlot(plan, step);
        return SlotKey(slot, index >= 0 ? UtilityKeys[index] : slot.Length > 0 ? slot : step.DefaultKey);
    }

    public int UtilityIndex(PracticePlan plan, PracticeStep step)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(step);
        if (step.Id <= 0) return -1;
        var bar = Bar(plan);
        var direct = Array.IndexOf(bar, step.Id);
        if (direct >= 0) return direct;
        var source = plan.Utilities.FirstOrDefault(s => s.FlipSkill == step.Id || (step.Id == 42924 && s.Id == 46148));
        return source == null ? -1 : Array.IndexOf(bar, source.Id);
    }

    public string HudSlot(PracticePlan plan, PracticeStep step)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(step);
        var profession = ProfessionSlot(plan, step);
        if (profession > 0) return $"F{profession}";
        var utility = UtilityIndex(plan, step);
        if (utility >= 0) return (7 + utility).ToString(System.Globalization.CultureInfo.InvariantCulture);
        // Reports can omit the slot for chapters. The visible bar still has to match.
        if (WeaponIndex.ForSkill(step.Id) is { Weapon: WeaponBar.Justice } chapter)
            return chapter.Slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return step.Slot is "Heal" or "Elite" or "Weapon_1" or "Weapon_2" or "Weapon_3" or "Weapon_4" or "Weapon_5"
            ? step.DefaultKey : "";
    }

    public SkillCue? Highlight(PracticePlan plan, HudLayout layout, PracticeStep? step, decimal? seconds)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(layout);
        if (step == null || plan.Source == "Manual" || UtilityConflict(plan, UtilityIndex(plan, step))) return null;
        var slot = HudSlot(plan, step);
        if (layout.Icons.FirstOrDefault(i => i.Slot == slot) is not { } icon) return null;
        var lesson = plan.Lessons.GetValueOrDefault(step.Id);
        var tip = SkillLesson.Tip(step, lesson);
        if (tip.Length == 0) tip = lesson?.Description is { Length: > 0 } text ? text :
            "Timed practice. Check that the visible weapon or kit matches this step.";
        var key = Key(plan, step);
        if (key == slot && !HudKeys.ContainsKey(slot) && !plan.Bindings.ContainsKey(step.Id))
            key += "?";
        return new SkillCue(icon, key.Length == 0 ? "?" : key, step.Name, tip, seconds);
    }

    public void AssignUtility(PracticePlan plan, int index, int skill)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if ((uint)index >= 3 || skill < 0) throw new ArgumentOutOfRangeException(nameof(index));
        var bar = Bar(plan);
        var old = Array.IndexOf(bar, skill);
        if (skill != 0 && old >= 0) bar[old] = bar[index];
        bar[index] = skill;
        UtilityBars[plan.Guide ?? plan.Title] = bar;
        if (skill > 0)
        {
            void ClearOverride(PracticePlan item)
            {
                item.Bindings.Remove(skill);
                if (item.Utilities.FirstOrDefault(s => s.Id == skill)?.FlipSkill is int flip)
                    item.Bindings.Remove(flip);
            }
            ClearOverride(plan);
            if (plan.Guide != null)
                foreach (var other in Plans.Where(p => p.Guide == plan.Guide)) ClearOverride(other);
        }
    }

    public IEnumerable<BuildTrial> Matches() => Trials
        .Where(t => (PreferredWeapon == null || t.Weapons.Contains(PreferredWeapon, StringComparer.OrdinalIgnoreCase)) &&
                    (PreferredRole == null || t.Role == PreferredRole))
        .OrderByDescending(t => Ratings.GetValueOrDefault(t.Name)?.Again);

    public void Add(PracticePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var previous = Plans.FirstOrDefault(x => x.Title == plan.Title);
        if (previous != null)
        {
            foreach (var id in plan.Steps.Select(s => s.Id).Distinct())
                if (id > 0 && previous.Bindings.TryGetValue(id, out var key)) plan.Bindings.TryAdd(id, key);
            Plans.Remove(previous);
        }
        Plans.Insert(0, plan);
        LastPlan = plan.Title;
    }

    private static string LocalPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Gw2LegendaryTracker", "practice.json");

    public static PracticeLibrary Load(string? path = null)
    {
        path ??= LocalPath;
        if (!File.Exists(path)) return new();
        var library = JsonSerializer.Deserialize<PracticeLibrary>(File.ReadAllBytes(path));
        if (library?.Plans == null || library.Ratings == null || library.UtilityKeys?.Length != 3 ||
            library.UtilityKeys.Any(k => k == null) || library.UtilityBars == null || !library.ValidProfessionData() ||
            library.UtilityBars.Values.Any(bar => bar?.Length != 3) ||
            library.Plans.Any(p => p?.Steps == null || p.Steps.Length is 0 or > 25000 || p.Bindings == null ||
                p.Utilities == null || p.Utilities.Any(s => s == null) || p.Lessons == null ||
                p.Steps.Any(s => s == null || string.IsNullOrWhiteSpace(s.Name))))
            throw new InvalidDataException("Invalid practice library.");
        return library;
    }

    public void Save(string? path = null)
    {
        path = Path.GetFullPath(path ?? LocalPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this));
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public static async Task<PracticePlan> WithSlotsAsync(PracticePlan plan, HttpClient client, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(client);
        var slots = new Dictionary<int, string>();
        var names = new Dictionary<int, string>();
        var flips = new Dictionary<int, int?>();
        var belts = new Dictionary<int, int?>();
        var lessons = new Dictionary<int, SkillLesson>();
        foreach (var batch in plan.Steps.Where(s => s.Id > 0 && s.Slot.Length == 0).Select(s => s.Id).Distinct().Take(300).Chunk(100))
        {
            var url = new Uri("https://api.guildwars2.com/v2/skills?lang=en&ids=" + string.Join(',', batch));
            try
            {
                using var response = await client.GetAsync(url, token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) continue;
                var data = await response.Content.ReadFromJsonAsync<JsonElement>(token).ConfigureAwait(false);
                if (data.ValueKind != JsonValueKind.Array) continue;
                foreach (var item in data.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var id) &&
                        id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number))
                    {
                        slots[number] = item.TryGetProperty("slot", out var slot) && slot.ValueKind == JsonValueKind.String
                            ? slot.GetString() ?? "" : "";
                        if (Lesson(item) is { } lesson) lessons[number] = lesson;
                        if (item.TryGetProperty("flip_skill", out var flip) && flip.ValueKind == JsonValueKind.Number &&
                            flip.TryGetInt32(out var target) && target > 0) flips[number] = target;
                        if (item.TryGetProperty("toolbelt_skill", out var belt) && belt.ValueKind == JsonValueKind.Number &&
                            belt.TryGetInt32(out var tool) && tool > 0) belts[number] = tool;
                        if (item.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
                            name.GetString() is { Length: > 0 } text) names[number] = text;
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException) { continue; }
        }
        return plan with
        {
            Lessons = lessons,
            Steps = plan.Steps.Select(s => slots.TryGetValue(s.Id, out var slot) ? s with
            {
                Slot = SkillLesson.ResolveSlot(s.Id, slot),
                FlipSkill = flips.GetValueOrDefault(s.Id),
                ToolbeltSkill = belts.GetValueOrDefault(s.Id),
                Name = s.Name.StartsWith("Skill #", StringComparison.Ordinal) ? names.GetValueOrDefault(s.Id, s.Name) : s.Name
            } : s with { Slot = SkillLesson.ResolveSlot(s.Id, s.Slot) }).ToArray()
        };
    }
}
