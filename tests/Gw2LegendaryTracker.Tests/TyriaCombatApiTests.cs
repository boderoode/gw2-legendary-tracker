using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class TyriaCombatApiTests
{
    [Fact]
    public async Task Loopback_requires_token_and_returns_source_and_marked_damage()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var storage = new CombatArchive(folder.FullName);
            var entry = storage.SaveSummary(new(1000, 500, 3000, false), true, DateTimeOffset.UtcNow);
            await using var api = new TyriaCombatApi(storage, () => new("ArcDPS bridge", "Test", new(1000, 500, 3000, true), false));
            await api.StartAsync();
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(api.Address) };
            using var forbidden = await client.GetAsync("/combat/history");
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", api.Token);
            Assert.Contains(entry.Id, await client.GetStringAsync("/combat/history"), StringComparison.Ordinal);
            var live = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync("/combat/live"));
            Assert.Equal(500, live.GetProperty("reading").GetProperty("dps").GetDouble());
            var detail = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync("/combat/" + entry.Id));
            Assert.Equal("Bridge summary", detail.GetProperty("source").GetString());
            Assert.Equal(500, detail.GetProperty("data").GetProperty("totals").GetProperty("dps").GetDouble());
            var compare = $"/combat/{entry.Id}/compare?reference={entry.Id}";
            var results = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync(compare)).GetProperty("data");
            Assert.Equal("All-target DPS", results[0].GetProperty("name").GetString());
            using var invalidReference = await client.GetAsync(compare + "&referencePhase=9");
            Assert.Equal(HttpStatusCode.NotFound, invalidReference.StatusCode);
            using var invalid = await client.GetAsync("/combat/" + entry.Id + "?phase=400");
            Assert.Equal(HttpStatusCode.NotFound, invalid.StatusCode);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Reads_revision_one_and_watches_once()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var storage = new CombatArchive(Path.Combine(folder.FullName, "storage"));
            var input = folder.CreateSubdirectory("inbox").FullName;
            var bytes = new byte[24 + 96 + 68 + 64 * 4];
            "EVTC20261218"u8.CopyTo(bytes);
            bytes[12] = 1;
            bytes[16] = 1;
            bytes[20] = 10;
            bytes[28] = 3;
            "Test"u8.CopyTo(bytes.AsSpan(48));
            bytes[116] = 1;
            bytes[120] = 12;
            "Skill"u8.CopyTo(bytes.AsSpan(124));
            for (var i = 0; i < 4; i++)
            {
                var offset = 188 + i * 64;
                System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(offset), 1000 + i * 1000);
                bytes[offset + 8] = 10;
                bytes[offset + 36] = 12;
                bytes[offset + 48] = 1;
                bytes[offset + 56] = i switch { 0 => 1, 3 => 2, _ => 0 };
                if (i == 1) bytes[offset + 24] = 200;
                if (i == 2) { bytes[offset + 28] = 100; bytes[offset + 49] = 1; }
            }

            var path = Path.Combine(input, "fight.evtc");
            File.WriteAllBytes(path, bytes);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(-10));
            var watch = new CombatInbox(storage, input);
            Assert.Equal(1, watch.Scan().Imported);
            Assert.Equal(0, watch.Scan().Imported);
            var report = storage.Load(Assert.Single(storage.ListReports()).Id);
            Assert.True(report.IsEvtc);
            Assert.StartsWith("Test", report.Players[0], StringComparison.Ordinal);
            Assert.Equal(100, report.Measurements(0, 0, 0).Dps);
            Assert.Equal(2, report.Analyze(0, 0, 0).Skills.Count);
            var compressed = path + ".zip";
            using (var zip = System.IO.Compression.ZipFile.Open(compressed, System.IO.Compression.ZipArchiveMode.Create))
            using (var file = zip.CreateEntry("fight.evtc").Open()) file.Write(bytes);
            storage.Import(compressed);
            Assert.Single(storage.ListReports());
            File.WriteAllBytes(path, bytes[..^1]);
            Assert.Throws<InvalidDataException>(() => storage.Import(path));
        }
        finally { folder.Delete(true); }
    }
}
