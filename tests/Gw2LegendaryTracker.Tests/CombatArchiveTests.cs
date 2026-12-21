using System.Text.Json;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class CombatArchiveTests
{
    private const string Report = """
    {
      "fightName":"Test wing", "success":true, "recordedBy":"Second",
      "players":[{"name":"First","dpsAll":[{}]},{
        "name":"Second","profession":"Engineer","dpsAll":[{"dps":200,"damage":1000},{"dps":50,"damage":100}],
        "dpsTargets":[[{"dps":100,"damage":500}]],
        "damage1S":[[0,500,500,500,500,1000]],
        "defenses":[{"damageTaken":120}],
        "buffUptimes":[{"id":740,"buffData":[{"presence":80,"uptime":20}],"states":[[0,1],[2000,0],[3000,1]]}],
        "totalDamageTaken":[[{"id":4,"totalDamage":120}]],
        "totalDamageDist":[[{"id":3,"totalDamage":1000,"missed":1,"connectedHits":3,"crit":2,"critDamage":800}]],
        "rotation":[{"id":3,"skills":[{"castTime":300}]}],
        "targetDamageDist":[[[{"id":3,"totalDamage":500}]]]
      }],
      "phases":[{"name":"Full fight","start":0,"end":5000},{"name":"Phase 2","start":3000,"end":5000}],
      "targets":[{"name":"Boss"}],"skillMap":{"s3":{"name":"Jump Shot"}},
      "mechanics":[{"name":"Wave","mechanicsData":[{"actor":"First","time":1000},{"actor":"Second","time":2400}]}]
    }
    """;

    [Fact]
    public void Details_use_correct_actor_phase_and_target()
    {
        var report = new FightReport(JsonSerializer.Deserialize<JsonElement>(Report));
        Assert.Equal(1, report.Recorder);
        var full = report.Analyze(report.Recorder, 0, 0);
        Assert.Equal("200", full.Dps);
        Assert.Equal(2, full.Opportunities.Count);
        Assert.Contains("00:01 – 00:04", full.Opportunities[1].Name, StringComparison.Ordinal);
        Assert.Contains("Recorded casts   1", full.Skills[0].Detail, StringComparison.Ordinal);
        Assert.Equal("Jump Shot", full.Skills[0].Name);
        Assert.Equal(80, full.Boons[0].Value);
        Assert.Contains("00:02 – 00:03", full.Boons[0].Detail, StringComparison.Ordinal);
        Assert.Equal(1, full.Mechanics[0].Value);
        Assert.Empty(report.Analyze(1, 1, 0).Mechanics);
        Assert.Equal("50", report.Analyze(1, 1, 0).Dps);
        var boss = report.Analyze(1, 0, 1);
        Assert.Equal("100", boss.Dps);
        Assert.Equal(500, boss.Skills[0].Value);
        Assert.Equal(120, boss.Incoming[0].Value);
        Assert.Equal("—", report.Analyze(0, 0, 0).Taken);
    }

    [Fact]
    public void Gap_context_matches_actor_and_time_without_counting_invulnerable_ticks_as_casts()
    {
        var json = Report.Replace("\"defenses\":", "\"damageTaken1S\":[[0,10,10,100,100,120]],\"defenses\":", StringComparison.Ordinal)
            .Replace("\"missed\":1", "\"indirectDamage\":true,\"invulned\":90", StringComparison.Ordinal);
        var report = new FightReport(JsonSerializer.Deserialize<JsonElement>(json));
        var review = report.Analyze(1, 0, 0).Opportunities;
        Assert.Equal(2, review.Count);
        Assert.StartsWith("No damage", review[0].Name, StringComparison.Ordinal);
        Assert.Contains("Damage taken   90", review[0].Detail, StringComparison.Ordinal);
        Assert.Contains("Without Might", review[0].Detail, StringComparison.Ordinal);
        Assert.Contains("00:02   Wave", review[0].Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("00:01   Wave", review[0].Detail, StringComparison.Ordinal);
        Assert.Equal(90, review[1].Value);
        Assert.Contains("00:02", review[1].Name, StringComparison.Ordinal);
        Assert.Empty(report.Analyze(1, 1, 0).Opportunities);
    }

    [Fact]
    public void Untrusted_parser_package_is_rejected_without_processing_and_original_log_is_preserved()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var archive = new CombatArchive(folder.FullName);
            var path = Path.Combine(folder.FullName, "test.evtc");
            var log = new byte[32];
            "EVTC"u8.CopyTo(log);
            File.WriteAllBytes(path, log);
            File.WriteAllBytes(Path.Combine(folder.FullName, "GW2EI-v3.34.0.0.zip"), new byte[4165274]);
            Assert.True(archive.FullLogs);
            var error = Assert.Throws<InvalidDataException>(() => archive.Import(path));
            Assert.Contains("checksum", error.Message, StringComparison.Ordinal);
            archive.DisableFullLogs();
            Assert.False(archive.FullLogs);
            Assert.Equal(log, File.ReadAllBytes(path));
            Assert.Empty(archive.ListReports());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Comparison_uses_equal_opening_windows_and_full_phase_skill_rates()
    {
        var current = new FightReport(JsonSerializer.Deserialize<JsonElement>(
            Report.Replace("\"fightName\":", "\"gW2Build\":121713,\"fightName\":", StringComparison.Ordinal)));
        var reference = new FightReport(JsonSerializer.Deserialize<JsonElement>(Report
            .Replace("Test wing", "Golem", StringComparison.Ordinal)
            .Replace("\"fightName\":", "\"gw2Build\":211544,\"fightName\":", StringComparison.Ordinal)
            .Replace("\"end\":5000", "\"end\":10000", StringComparison.Ordinal)
            .Replace("500,1000]", "500,1500]", StringComparison.Ordinal)
            .Replace("\"totalDamage\":1000", "\"totalDamage\":3000", StringComparison.Ordinal)));
        var rows = current.Compare(1, 0, reference, 1, 0);
        Assert.Contains("Different encounters", rows[0].Detail, StringComparison.Ordinal);
        Assert.Contains("Different game builds", rows[0].Detail, StringComparison.Ordinal);
        Assert.Contains("121,713 / 211,544", rows[0].Detail, StringComparison.Ordinal);
        Assert.Equal(-100, Assert.Single(rows, row => row.Key == "difference-s3").Value);
        var opening = Assert.Single(rows, row => row.Key == "opening-dps");
        Assert.Contains("5s   200 / 300 DPS", opening.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("10s", opening.Detail, StringComparison.Ordinal);
        var missing = current.Compare(1, 1, reference, 1, 0);
        Assert.DoesNotContain(missing, row => row.Key is "opening-dps" or "difference-s3");
    }

    private sealed class BenchmarkHandler(string html) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri!;
            if (url.Host != "snowcrows.com")
            {
                Assert.Equal("https://dps.report/getJson?permalink=https%3A%2F%2Fdps.report%2Fabc_golem", url.AbsoluteUri);
            }
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(url.Host == "snowcrows.com" ? html : Report)
            });
        }
    }

    [Fact]
    public async Task Snow_crows_import_requires_one_report_and_comparison_respects_phase_boundaries()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var archive = new CombatArchive(folder.FullName);
            const string page = "https://snowcrows.com/builds/raids/thief/condition-antiquary-dagger-only";
            const string link = """<a href="https://dps.report/abc_golem">DPS Report</a>""";
            using var client = new HttpClient(new BenchmarkHandler(link));
            var item = await archive.FromReportAsync(client, page, CancellationToken.None);
            var report = archive.Load(item.Id);
            var comparison = report.Compare(1, 0, report, 1, 0);
            Assert.Equal(1, comparison[0].Ratio);
            Assert.Contains(comparison, x => x.Name == "Jump Shot" && x.Amount == "1 / 1 casts");
            Assert.Contains(comparison, x => x.Name == "Might" && x.Value == 0);
            var phase = report.Compare(1, 1, report, 1, 0);
            Assert.Equal(0.25, phase[0].Ratio);
            Assert.DoesNotContain(phase, x => x.Name == "Jump Shot");
            Assert.DoesNotContain(phase, x => x.Name == "Might");
            using var ambiguous = new HttpClient(new BenchmarkHandler(link + link.Replace("abc", "def", StringComparison.Ordinal)));
            await Assert.ThrowsAsync<InvalidDataException>(() => archive.FromReportAsync(ambiguous, page, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidDataException>(() => archive.FromReportAsync(client, page.Replace("snowcrows.com", "snowcrows.com.example", StringComparison.Ordinal), CancellationToken.None));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Local_copy_deduplicates_and_keeps_review_marks_separate()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(folder.FullName, "source.json");
            var storage = new CombatArchive(Path.Combine(folder.FullName, "archive"));
            File.WriteAllText(file, Report);
            var entry = storage.Import(file);
            storage.SaveMarks(entry.Id, ["1-0-s4"]);
            Assert.Equal(entry, storage.Import(file));
            Assert.Single(storage.ListReports());
            Assert.Contains("1-0-s4", storage.Marks(entry.Id));
            Assert.Equal("Clear", storage.Load(entry.Id).Outcome);
            storage.Remove(entry.Id);
            Assert.Empty(storage.ListReports());
            Assert.Equal(Report, File.ReadAllText(file));
            File.WriteAllText(file, "{}");
            Assert.Throws<InvalidDataException>(() => storage.Import(file));
            Assert.Throws<InvalidDataException>(() => storage.Load("../source"));
            var summary = storage.SaveSummary(new(1000, 500, 3000, false), false, DateTimeOffset.UtcNow);
            var saved = storage.Load(summary.Id);
            Assert.True(saved.IsSummary);
            var stats = saved.Analyze(0, 0, 0);
            Assert.Equal("500", stats.Dps);
            Assert.Empty(stats.Boons);
            Assert.Empty(stats.Incoming);
            Assert.Equal(2, stats.Skills.Count);
        }
        finally { folder.Delete(true); }
    }
}
