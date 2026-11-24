using System.Globalization;
using System.Text.RegularExpressions;

namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>A row of a collection page's table: the wiki page of the item, and the zone the wiki lists for it.</summary>
/// <param name="Page">The wiki page title of the item, e.g. "Rising Stars (trophy)".</param>
public sealed record WikiCollectionRow(string Page, string? Zone)
{
    /// <summary>The item's name without the wiki's disambiguation, e.g. "Rising Stars".</summary>
    public string Name => WikiCollectionParser.WithoutDisambiguation(Page);
}

/// <summary>What an item, NPC, event or object page of the wiki tells about where it is.</summary>
/// <param name="ItemId">The item id from the infobox, to match the page with an achievement bit.</param>
/// <param name="Links">Pages linked from the hint and the acquisition text, in order, without duplicates.</param>
/// <param name="Coordinates">Continent coordinates from the infobox (<c>| coordinates = [x, y]</c>), when given.</param>
public sealed record WikiPage(int? ItemId, string Hint, string Acquisition, IReadOnlyList<string> Links, (double X, double Y)? Coordinates)
{
    public bool Equals(WikiPage? other) =>
        other is not null && ItemId == other.ItemId && Hint == other.Hint && Acquisition == other.Acquisition
        && Links.SequenceEqual(other.Links) && Coordinates == other.Coordinates;

    public override int GetHashCode() => HashCode.Combine(ItemId, Hint, Links.Count);

    /// <summary>The hint and the acquisition text as plain text, for place names that are not linked.</summary>
    public string PlainText => WikiCollectionParser.Plain($"{Hint} {Acquisition}");
}

/// <summary>
/// Reads the parts of Guild Wars 2 Wiki pages (wikitext from the MediaWiki API) that say where a collection step is.
/// Everything is tolerant: a page in another shape gives empty results, never an exception.
/// </summary>
public static partial class WikiCollectionParser
{
    /// <summary>The rows of <c>{{collection table row | Item | col1 = [[Zone]] }}</c>, in the page's order.</summary>
    public static IReadOnlyList<WikiCollectionRow> CollectionRows(string? wikitext)
    {
        if (string.IsNullOrEmpty(wikitext))
        {
            return [];
        }

        var rows = new List<WikiCollectionRow>();
        foreach (Match row in CollectionRowRegex().Matches(wikitext))
        {
            var page = row.Groups["page"].Value.Trim();
            if (page.Length == 0)
            {
                continue;
            }

            var zone = ZoneRegex().Match(row.Groups["rest"].Value) is { Success: true } z ? z.Groups["zone"].Value.Trim() : null;
            rows.Add(new WikiCollectionRow(page, string.IsNullOrEmpty(zone) ? null : zone));
        }

        return rows;
    }

    /// <summary>The target of <c>#REDIRECT [[Page]]</c>, or <c>null</c> when the page is not a redirect.</summary>
    public static string? RedirectTarget(string? wikitext) =>
        wikitext is not null && RedirectRegex().Match(wikitext) is { Success: true } m ? m.Groups["page"].Value.Trim() : null;

    public static WikiPage Page(string? wikitext)
    {
        wikitext ??= string.Empty;
        var hint = InfoboxValue(wikitext, "hint") ?? string.Empty;
        var acquisition = AcquisitionRegex().Match(wikitext) is { Success: true } a ? a.Groups["text"].Value.Trim() : string.Empty;
        int? itemId = int.TryParse(InfoboxValue(wikitext, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;

        (double, double)? coordinates = null;
        if (CoordinatesRegex().Match(wikitext) is { Success: true } c
            && double.TryParse(c.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            && double.TryParse(c.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            && double.IsFinite(x) && double.IsFinite(y))
        {
            coordinates = (x, y);
        }

        return new WikiPage(itemId, hint, acquisition, Links($"{hint}\n{acquisition}"), coordinates);
    }

    /// <summary>The targets of <c>[[Page]]</c> and <c>[[Page|text]]</c> links, without sections and duplicates.</summary>
    public static IReadOnlyList<string> Links(string text) =>
        [.. LinkRegex().Matches(text)
            .Select(m => m.Groups["page"].Value.Trim())
            .Where(p => p.Length > 0 && !p.Contains(':', StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Wikitext as readable text: links become their text, templates and markup disappear.</summary>
    public static string Plain(string text)
    {
        var plain = PipedLinkRegex().Replace(text, "${text}");
        plain = TemplateRegex().Replace(plain, string.Empty);
        plain = plain.Replace("'''", string.Empty, StringComparison.Ordinal).Replace("''", string.Empty, StringComparison.Ordinal);
        plain = plain.Replace("\n* ", " ", StringComparison.Ordinal).TrimStart('*', ' ');
        return WhitespaceRegex().Replace(plain, " ").Trim();
    }

    /// <summary>"Rising Stars (trophy)" becomes "Rising Stars".</summary>
    public static string WithoutDisambiguation(string page) => DisambiguationRegex().Replace(page, string.Empty).Trim();

    private static string? InfoboxValue(string wikitext, string key) =>
        new Regex($@"^\s*\|\s*{Regex.Escape(key)}\s*=\s*(?<value>[^\r\n]*)", RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))
            .Match(wikitext) is { Success: true } m ? m.Groups["value"].Value.Trim() : null;

    [GeneratedRegex(@"\{\{\s*collection table row\s*\|\s*(?<page>[^|}]+?)\s*(?<rest>\|[^}]*)?\}\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex CollectionRowRegex();

    [GeneratedRegex(@"col1\s*=\s*\[\[(?<zone>[^\]|]+)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ZoneRegex();

    [GeneratedRegex(@"^\s*#REDIRECT\s*\[\[(?<page>[^\]|#]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex RedirectRegex();

    [GeneratedRegex(@"==\s*Acquisition\s*==(?<text>.*?)(?=\r?\n==|\z)", RegexOptions.Singleline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AcquisitionRegex();

    [GeneratedRegex(@"\|\s*coordinates\s*=\s*\[\s*(?<x>-?[\d.]+)\s*,\s*(?<y>-?[\d.]+)\s*\]", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex CoordinatesRegex();

    [GeneratedRegex(@"\[\[(?<page>[^\]|#]+)(#[^\]|]*)?(\|[^\]]*)?\]\]", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"\[\[(?:[^\]|]+\|)?(?<text>[^\]]+)\]\]", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PipedLinkRegex();

    [GeneratedRegex(@"\{\{[^{}]*\}\}", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex TemplateRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\s*\([^)]*\)\s*$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex DisambiguationRegex();
}
