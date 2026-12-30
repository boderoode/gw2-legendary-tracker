using System.Text.RegularExpressions;

namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>The parts of one precursor journey, e.g. "Astralaria" with parts I to IV, in order.</summary>
public sealed record CollectionGroup(string Name, string Category, IReadOnlyList<CollectionDefinition> Parts)
{
    public bool Independent { get; init; }
    public int? RequiredCount { get; init; }

    public bool Equals(CollectionGroup? other) =>
        other is not null && Independent == other.Independent && RequiredCount == other.RequiredCount && Name == other.Name && Category == other.Category && Parts.SequenceEqual(other.Parts);

    public override int GetHashCode() => HashCode.Combine(Name, Category, Parts.Count);

    public int StepCount => Parts.Sum(p => p.Bits.Count);
}

/// <summary>Which achievements are collections, and how "Astralaria I: The Device" … "IV: The Cosmos" belong together.</summary>
public static partial class CollectionGroups
{
    /// <summary>"Legendary Weapons", "Legendary Armor", "Legendary Trinkets", "Legendary Backpacks", "Legendary Spear: …".</summary>
    public static bool IsLegendaryCategory(string categoryName) =>
        categoryName.StartsWith("Legendary ", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A collection has steps; the "Legendary Weapon: Sunrise" achievements that only record crafting the legendary
    /// are not collections to work on.
    /// </summary>
    public static bool IsCollection(CollectionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Bits.Count > 0
            && !definition.Name.StartsWith("Legendary ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Astralaria III: The Mechanism" gives ("Astralaria", 3); a name without a part number is a group of one.</summary>
    public static (string Group, int Part) Split(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var match = PartRegex().Match(name);
        return match.Success && Roman(match.Groups["part"].Value) is var part and > 0
            ? (match.Groups["group"].Value.Trim(), part)
            : (name.Trim(), 1);
    }

    /// <summary>Groups collections by journey, in the order of their categories and first appearance; parts by number.</summary>
    public static IReadOnlyList<CollectionGroup> Group(IEnumerable<CollectionListing> listings)
    {
        ArgumentNullException.ThrowIfNull(listings);
        return
        [
            .. listings
                .OrderBy(l => l.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Order)
                .GroupBy(l => (Split(l.Definition.Name).Group, l.Category))
                .Select(g => new CollectionGroup(
                    g.Key.Group,
                    g.Key.Category,
                    [.. g.OrderBy(l => Split(l.Definition.Name).Part).ThenBy(l => l.Order).Select(l => l.Definition)])),
        ];
    }

    private static int Roman(string text)
    {
        var values = new Dictionary<char, int> { ['I'] = 1, ['V'] = 5, ['X'] = 10 };
        var total = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var value = values[text[i]];
            total += i + 1 < text.Length && values[text[i + 1]] > value ? -value : value;
        }

        return total;
    }

    [GeneratedRegex(@"^(?<group>.+?)\s+(?<part>[IVX]{1,4}):\s", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PartRegex();
}
