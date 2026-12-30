using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

public sealed partial class PracticeLibrary
{
    private static SkillLesson? Lesson(JsonElement skill)
    {
        static string Text(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()?.Trim() ?? "" : "";
        var description = Markup().Replace(Text(skill, "description"), "").Replace('\n', ' ');
        var tags = new List<string>();
        string? field = null, finisher = null;
        var stun = false;
        if (skill.TryGetProperty("facts", out var facts) && facts.ValueKind == JsonValueKind.Array)
        {
            foreach (var fact in facts.EnumerateArray())
            {
                if (fact.ValueKind != JsonValueKind.Object) continue;
                switch (Text(fact, "type"))
                {
                    case "Recharge" when fact.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Number &&
                        value.TryGetDouble(out var seconds) && seconds is > 0 and <= 3600:
                        tags.Add($"Base recharge {seconds.ToString("0.##", CultureInfo.InvariantCulture)}s");
                        break;
                    case "ComboField" when Text(fact, "field_type") is { Length: > 0 } kind:
                        field = kind;
                        tags.Add(kind + " field");
                        break;
                    case "ComboFinisher" when Text(fact, "finisher_type") is { Length: > 0 } finish:
                        finisher = finish;
                        tags.Add(finish + " finisher");
                        break;
                    case "StunBreak" when fact.TryGetProperty("value", out var flag) && flag.ValueKind == JsonValueKind.True:
                        stun = true;
                        tags.Add("Stun break");
                        break;
                    case "Buff" when Text(fact, "status") is { Length: > 0 } status:
                        tags.Add(status);
                        break;
                }
            }
        }
        if (tags.Count == 0 && description.Length == 0) return null;
        return new(description, string.Join(" · ", tags.Distinct().Take(5)), field, finisher, stun);
    }

    [GeneratedRegex("<[^>]*>", RegexOptions.NonBacktracking)]
    private static partial Regex Markup();
}
