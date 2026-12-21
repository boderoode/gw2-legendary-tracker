using System.Security.Cryptography;
using System.Text.Json;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

public sealed record ArchiveEntry(string Id, string Name, string Date, string Outcome)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTimeOffset? Started => DateTimeOffset.TryParse(Date?.Replace(" UTC", " +00:00", StringComparison.Ordinal),
        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var value)
        ? value : null;

    public string Caption => $"{Outcome}   ·   {Date}";
}

public sealed partial class CombatArchive(string folder)
{
    public static CombatArchive Local() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gw2LegendaryTracker", "Combat"));

    private const int Limit = 128 * 1024 * 1024;
    internal string DirectoryPath => Path.GetFullPath(folder);
    private string WatchFile => Path.Combine(folder, "watch.path");

    public string? WatchFolder
    {
        get
        {
            if (!File.Exists(WatchFile)) return null;
            var path = File.ReadAllText(WatchFile);
            return Path.IsPathFullyQualified(path) && !path.Contains('\0') ? path : null;
        }
        set
        {
            if (value == null)
            {
                if (File.Exists(WatchFile)) File.Delete(WatchFile);
                return;
            }
            Directory.CreateDirectory(folder);
            File.WriteAllText(WatchFile, Path.GetFullPath(value));
        }
    }

    private string PathFor(string id, string suffix)
    {
        if (id.Length != 64 || !id.All(char.IsAsciiHexDigit)) throw new InvalidDataException("Invalid report identifier.");
        return Path.Combine(folder, id + suffix);
    }

    public List<ArchiveEntry> ListReports()
    {
        Directory.CreateDirectory(folder);
        var entries = new List<ArchiveEntry>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.index"))
        {
            try
            {
                var entry = JsonSerializer.Deserialize<ArchiveEntry>(File.ReadAllText(file));
                if (entry?.Id == Path.GetFileNameWithoutExtension(file) && entry is not null && File.Exists(PathFor(entry.Id, ".json")))
                    entries.Add(entry);
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
            {
                // A damaged index must not hide other reports.
            }
        }

        return entries.OrderByDescending(e => e.Started).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
    }

    private static byte[] Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is 0 or > Limit) throw new InvalidDataException("Choose a JSON file up to 128 MB.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static FightReport Parse(byte[] bytes) =>
        new(JsonSerializer.Deserialize<JsonElement>(bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble) ? bytes.AsSpan(3) : bytes));

    private string Package => Path.Combine(folder, "GW2EI-" + EliteInsights.Version + ".zip");
    public bool FullLogs => File.Exists(Package);
    public Task EnableFullLogsAsync(CancellationToken token) => EliteInsights.InstallAsync(Package, token);
    public void DisableFullLogs() => File.Delete(Package);

    public ArchiveEntry Import(string path, CancellationToken token = default)
    {
        var bytes = Read(path);
        if (!bytes.AsSpan().StartsWith("EVTC"u8) && !bytes.AsSpan().StartsWith("PK"u8))
            return Store(bytes);
        var raw = EvtcImport.Unpack(bytes, Limit);
        if (!FullLogs) return Store(EvtcImport.ConvertFile(raw));

        // EI includes parse timestamps. Identify reimports by source log and parser version.
        var id = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(
            EliteInsights.Version + Convert.ToHexString(SHA256.HashData(raw)))));
        if (File.Exists(PathFor(id, ".index")) && File.Exists(PathFor(id, ".json")))
        {
            var saved = JsonSerializer.Deserialize<ArchiveEntry>(File.ReadAllText(PathFor(id, ".index")));
            if (saved?.Id == id) return saved;
        }
        return Store(EliteInsights.Parse(Package, raw, Limit, token), id);
    }

    public async Task<ArchiveEntry> FromReportAsync(HttpClient client, string link, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (IsBuild(link))
        {
            var html = await ReadBuildAsync(client, link, token).ConfigureAwait(false);
            link = BenchmarkLink(html);
        }
        return await StoreReportAsync(client, link, token).ConfigureAwait(false);
    }

    public static bool IsBuild(string link) =>
        Uri.TryCreate(link, UriKind.Absolute, out var build) && build.Scheme == "https" &&
            build.Host == "snowcrows.com" && build.IsDefaultPort && build.UserInfo.Length == 0 &&
            build.AbsolutePath.StartsWith("/builds/", StringComparison.Ordinal) && build.Query.Length == 0 &&
            build.AbsolutePath.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-');

    internal static async Task<string> ReadBuildAsync(HttpClient client, string link, CancellationToken token)
    {
            if (!IsBuild(link)) throw new InvalidDataException("Expected a Snow Crows build.");
            using var page = await client.GetAsync(new Uri(link), HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            page.EnsureSuccessStatusCode();
            await page.Content.LoadIntoBufferAsync(4 * 1024 * 1024, token).ConfigureAwait(false);
            return await page.Content.ReadAsStringAsync(token).ConfigureAwait(false);
    }

    internal static string BenchmarkLink(string html)
    {
            var reports = System.Text.RegularExpressions.Regex.Matches(html,
                """href\s*=\s*["'](https://dps\.report/[a-zA-Z0-9_-]+)["']""",
                System.Text.RegularExpressions.RegexOptions.NonBacktracking)
                .Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).Take(2).ToArray();
            if (reports.Length != 1)
                throw new InvalidDataException("No unique benchmark found. Paste the DPS Report link from the build.");
            return reports[0];
    }

    private async Task<ArchiveEntry> StoreReportAsync(HttpClient client, string link, CancellationToken token)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Host != "dps.report" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
            uri.AbsolutePath.Length is < 2 or > 160 || !uri.AbsolutePath.AsSpan(1).ToString().All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidDataException("Paste a dps.report or Snow Crows build link.");
        var endpoint = new Uri("https://dps.report/getJson?permalink=" + Uri.EscapeDataString(uri.GetLeftPart(UriPartial.Path)));
        using var response = await client.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(Limit, token).ConfigureAwait(false);
        return Store(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
    }

    public ArchiveEntry SaveFight(FightSnapshot fight, DateTimeOffset savedAt)
    {
        if (fight.Reading.InCombat || fight.Reading.Total <= 0 ||
            fight.Players.FirstOrDefault(p => p.Actor == 0)?.Total != fight.Reading.Total)
            throw new InvalidDataException("Incomplete personal damage breakdown.");

        static object[] Rows(SkillDamage[] skills) => skills.Select(s => (object)new
        {
            id = s.Id, indirectDamage = s.Indirect, totalDamage = s.Damage,
            connectedHits = s.Hits, crit = s.Indirect ? (int?)null : s.Crits,
            critDamage = s.Indirect ? (long?)null : s.CriticalDamage, min = s.Min, max = s.Max
        }).ToArray();

        var skills = fight.Players.SelectMany(p => p.Skills.Concat(p.Taken)).ToArray();
        object Names(bool indirect) => skills.Where(s => s.Indirect == indirect).DistinctBy(s => s.Id)
            .ToDictionary(s => (indirect ? "b" : "s") + s.Id, s => new { name = s.Name });
        return Store(JsonSerializer.SerializeToUtf8Bytes(new
        {
            fightName = $"ArcDPS   ·   {fight.Reading.DurationMs / 60000:00}:{fight.Reading.DurationMs / 1000 % 60:00}   ·   {fight.Reading.Dps:N0} DPS",
            timeStartStd = savedAt.UtcDateTime.AddMilliseconds(-fight.Reading.DurationMs)
                .ToString("yyyy-MM-dd HH:mm:ss 'UTC'", System.Globalization.CultureInfo.InvariantCulture),
            bridgeSource = true, recordedBy = "You",
            phases = new[] { new { name = "Your combat window", start = 0, end = Math.Max(1000, fight.Reading.DurationMs) } },
            players = fight.Players.Select(p => new
            {
                name = p.Name, profession = p.Group > 0 ? $"Group {p.Group}" : "All targets",
                dpsAll = new[] { new { damage = p.Total, dps = fight.Rate(p.Total) } },
                damageTaken1S = p.Actor == 0 && fight.IncomingTimeline != null ? new[] { fight.IncomingTimeline } : null,
                damage1S = p.Actor == 0 && fight.Timeline != null ? new[] { fight.Timeline } : null,
                totalDamageDist = new[] { Rows(p.Skills) },
                defenses = p.Actor == 0 && p.Received > 0 ? new[] { new { damageTaken = p.Received } } : null,
                totalDamageTaken = p.Actor == 0 ? new[] { Rows(p.Taken) } : null
            }),
            skillMap = Names(false), buffMap = Names(true)
        }));
    }

    public ArchiveEntry SaveSummary(DamageReading reading, bool bridge, DateTimeOffset savedAt)
    {
        if (reading.InCombat || reading.Total <= 0) throw new InvalidDataException("Finish the fight first.");
        var source = bridge ? "Bridge summary" : "OCR estimate";
        return Store(JsonSerializer.SerializeToUtf8Bytes(new
        {
            fightName = source, timeStartStd = savedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", System.Globalization.CultureInfo.InvariantCulture),
            summarySource = source,
            phases = new[] { new { name = "Recorded interval", start = 0, end = reading.DurationMs } },
            players = new[] { new
            {
                name = "Personal", profession = "All targets",
                dpsAll = new[] { new { damage = reading.Total, dps = reading.Dps } },
                totalDamageDist = new[] { new[] { new { id = 1, totalDamage = reading.Strike }, new { id = 2, totalDamage = reading.Condition } } },
            } },
            skillMap = new { s1 = new { name = "Strike damage" }, s2 = new { name = "Condition damage" } },
        }));
    }

    private ArchiveEntry Store(byte[] bytes, string? sourceId = null)
    {
        if (bytes.Length > Limit) throw new InvalidDataException("Report too large.");
        var report = Parse(bytes);
        var id = sourceId ?? Convert.ToHexString(SHA256.HashData(bytes));
        var entry = new ArchiveEntry(id, report.Name, report.Date, report.Outcome);
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(PathFor(id, ".json"), bytes);
        File.WriteAllText(PathFor(id, ".index"), JsonSerializer.Serialize(entry));
        return entry;
    }

    public FightReport Load(string id) => Parse(Read(PathFor(id, ".json")));

    public HashSet<string> Marks(string id)
    {
        var path = PathFor(id, ".marks");
        return File.Exists(path) ? new(File.ReadAllLines(path), StringComparer.Ordinal) : [];
    }

    public void SaveMarks(string id, HashSet<string> marks) => File.WriteAllLines(PathFor(id, ".marks"), marks);

    public void Remove(string id)
    {
        foreach (var suffix in new[] { ".json", ".marks", ".index" })
            File.Delete(PathFor(id, suffix));
    }
}
