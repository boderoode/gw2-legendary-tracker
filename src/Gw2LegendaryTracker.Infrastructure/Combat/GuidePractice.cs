using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

/// <summary>Extract only explicitly ordered lists. Never execute embedded content or follow arbitrary links.</summary>
public static partial class GuidePractice
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking;
    [GeneratedRegex(@"<h[123]\b[^>]*>", Options)]
    private static partial Regex Headings();
    [GeneratedRegex("""\bid\s*=\s*["'](opener|opening|loop|rotation)["']""", Options)]
    private static partial Regex Section();
    [GeneratedRegex(@"<ol\b[^>]*>(.*?)</ol>", Options)]
    private static partial Regex Lists();
    [GeneratedRegex(@"<li\b[^>]*>(.*?)</li>", Options)]
    private static partial Regex Items();
    [GeneratedRegex("""<span\b[^>]*data-armory-embed=["']skills["'][^>]*data-armory-ids=["'](\d+)["'][^>]*>""", Options)]
    private static partial Regex Skills();
    [GeneratedRegex("""<div\b[^>]*data-armory-embed=["']skills["'][^>]*data-armory-ids=["']([\d,]+)["'][^>]*>""", Options)]
    private static partial Regex Bars();
    [GeneratedRegex(@">\s*Morphs\s*</div>(.*?)</p>", Options)]
    private static partial Regex MorphSections();

    internal static int[] ReadMorphs(string html)
    {
        var sections = MorphSections().Matches(html);
        if (sections.Count != 1) return [];
        var ids = Skills().Matches(sections[0].Groups[1].Value).Select(m =>
            int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var id) ? id : 0).ToArray();
        return ids.Length == 3 && ids.Distinct().Count() == 3 && ids.All(PracticeLibrary.MorphNames.ContainsKey) ? ids : [];
    }
    [GeneratedRegex(@"<[^>]+>", Options)]
    private static partial Regex Tags();
    [GeneratedRegex(@"\bx\s*([2-9])\b", Options)]
    private static partial Regex Repeat();

    public static PracticePlan[] Read(string html, string guide)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (!CombatArchive.IsBuild(guide)) throw new InvalidDataException("Invalid build URL.");
        var title = PracticeLibrary.Trials.FirstOrDefault(b => b.Guide == guide)?.Name ??
            new Uri(guide).AbsolutePath.TrimEnd('/').Split('/').Last().Replace('-', ' ');
        var headings = Headings().Matches(html);
        var plans = new List<PracticePlan>();
        for (var i = 0; i < headings.Count && plans.Count < 12; i++)
        {
            var match = Section().Match(headings[i].Value);
            if (!match.Success) continue;
            var opener = match.Groups[1].Value.StartsWith("open", StringComparison.OrdinalIgnoreCase);
            var end = i + 1 == headings.Count ? html.Length : headings[i + 1].Index;
            var lists = Lists().Matches(html[headings[i].Index..end]);
            foreach (var list in lists.Take(opener ? 1 : 8))
            {
                var steps = new List<PracticeStep>();
                var line = 0;
                foreach (var item in Items().Matches(list.Groups[1].Value).Take(300))
                {
                    line++;
                    var value = item.Groups[1].Value;
                    var text = WebUtility.HtmlDecode(Tags().Replace(value, "")).Trim();
                    var ids = Skills().Matches(value).Select(m =>
                        int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var id) ? id : 0)
                        .Where(id => id > 0).Take(8).ToArray();
                    void Add(int id, string name, string slot = "", bool auto = false) =>
                        steps.Add(new(id, name, steps.Count * 1000, slot, auto));
                    if (text.Contains("Weapon Swap", StringComparison.OrdinalIgnoreCase))
                        Add(-1, "Weapon swap", "Swap");
                    else if (text.Contains("Auto Attack", StringComparison.OrdinalIgnoreCase))
                        Add(-2, "Auto attack", "Weapon_1", true);
                    else if (ids.Length == 0 || text.Contains('/') || text.Contains('(') ||
                        text.Contains(" or ", StringComparison.OrdinalIgnoreCase) || text.Contains('+'))
                        Add(-1000 - steps.Count, $"Check guide · line {line}", "Conditional");
                    else
                    {
                        var repeat = Repeat().Match(text);
                        var count = repeat.Success ? int.Parse(repeat.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
                        for (var n = 0; n < count; n++)
                            foreach (var id in ids) Add(id, $"Skill #{id}");
                    }
                }
                if (!steps.Any(step => step.Id > 0)) continue;
                var section = opener ? "Opener" : $"Loop {plans.Count(p => p.Source == "Guide loop") + 1}";
                plans.Add(new($"{title} · {section}", opener ? "Guide opener" : "Guide loop", steps.ToArray(), []) { Guide = guide });
            }
        }
        return plans.ToArray();
    }

    public static async Task<PracticePlan[]> ImportAsync(CombatArchive archive, HttpClient client, string link, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(client);
        var isBuild = CombatArchive.IsBuild(link);
        var html = isBuild ? await CombatArchive.ReadBuildAsync(client, link, token).ConfigureAwait(false) : "";
        var plans = isBuild ? Read(html, link).ToList() : [];
        try
        {
            using var benchmark = CancellationTokenSource.CreateLinkedTokenSource(token);
            if (plans.Count > 0) benchmark.CancelAfter(TimeSpan.FromSeconds(15));
            var report = await archive.FromReportAsync(client, isBuild ? CombatArchive.BenchmarkLink(html) : link, benchmark.Token).ConfigureAwait(false);
            var fight = archive.Load(report.Id);
            var plan = fight.Practice(fight.Recorder, 0);
            var name = PracticeLibrary.Trials.FirstOrDefault(t => t.Guide == link)?.Name ?? plan.Title;
            plans.Insert(0, plan with { Guide = link, Title = $"{name} · Timed {report.Id[..6]}", ReportId = report.Id });
        }
        catch (Exception ex) when (plans.Count > 0 && !token.IsCancellationRequested &&
            ex is InvalidDataException or HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            // Ordered steps remain usable without a benchmark.
        }

        token.ThrowIfCancellationRequested();
        var bars = Bars().Matches(html).Take(2).ToArray();
        var morphs = ReadMorphs(html);
        var bar = bars.Length == 1 ? bars[0].Groups[1].Value.Split(',').Take(6)
            .Select(s => int.TryParse(s, CultureInfo.InvariantCulture, out var id) ? id : 0).ToArray() : [];
        if (bar.Length != 5 || bar.Any(id => id <= 0) || bar.Distinct().Count() != 5) bar = [];
        var extra = bar.Select(id => new PracticeStep(id, $"Skill #{id}", 0));
        var combined = new PracticePlan("", "", plans.SelectMany(p => p.Steps).Concat(extra).DistinctBy(s => s.Id).ToArray(), []);
        var skills = await PracticeLibrary.WithSlotsAsync(combined, client, token).ConfigureAwait(false);
        var lookup = skills.Steps.ToDictionary(s => s.Id);
        PracticeStep[] utilities = bar.Select(id => lookup[id].Slot).SequenceEqual(["Heal", "Utility", "Utility", "Utility", "Elite"])
            ? bar[1..4].Select(id => lookup[id]).ToArray() : [];
        return plans.Select(plan => plan with
        {
            Utilities = utilities,
            Lessons = skills.Lessons,
            Morphs = morphs,
            HealToolbelt = utilities.Length == 3 ? lookup[bar[0]].ToolbeltSkill : null,
            Steps = plan.Steps.Select(step => step.Id <= 0 ? step : step with
            {
                Slot = lookup[step.Id].Slot,
                Name = step.Name.StartsWith("Skill #", StringComparison.Ordinal) ? lookup[step.Id].Name : step.Name
            }).ToArray()
        }).ToArray();
    }
}
