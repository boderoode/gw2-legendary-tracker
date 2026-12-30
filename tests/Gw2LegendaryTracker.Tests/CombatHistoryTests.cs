using System.Text.Json;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class CombatHistoryTests
{
    private static void WriteReport(string path, string date, string actor = "Tyria", bool challenge = false,
        string phase = "Burn", int boss = 1, bool swap = false)
    {
        object Player(string name) => new { name, profession = "Engineer", dpsAll = new[] { new { dps = 150 }, new { dps = 200 } } };
        var players = new[] { Player(actor), Player("Ally") };
        if (swap) Array.Reverse(players);
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            fightName = "Boss", timeStartStd = date, triggerID = boss, isCM = challenge, players,
            phases = new[] { new { name = "Full", start = 0, end = 5000 }, new { name = phase, start = 2000, end = 4000 } }
        }));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(-20));
    }

    [Fact]
    public void Previous_attempt_uses_absolute_time_and_matches_player_after_roster_changes()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var archive = new CombatArchive(root.FullName);
            var path = Path.Combine(root.FullName, "source.json");
            WriteReport(path, "2026-12-19 10:00:00 +00:00");
            var current = archive.Import(path);
            WriteReport(path, "2026-12-19 11:50:00 +02:00", swap: true);
            var expected = archive.Import(path);
            WriteReport(path, "2026-12-19 09:59:00 UTC", challenge: true);
            archive.Import(path);
            WriteReport(path, "2026-12-19 09:58:00 UTC", actor: "Someone");
            archive.Import(path);
            WriteReport(path, "2026-12-19 09:57:00 UTC", phase: "Split");
            archive.Import(path);
            WriteReport(path, "2026-12-19 09:56:00 UTC", boss: 55);
            archive.Import(path);
            WriteReport(path, "2026-12-19 09:10:00 -01:00");
            var newer = archive.Import(path);
            Assert.Equal(newer.Id, archive.ListReports()[0].Id);
            var report = archive.Load(current.Id);
            var previous = archive.FindPrevious(current, report, 0, 1);
            Assert.NotNull(previous);
            Assert.Equal(expected.Id, previous.Entry.Id);
            Assert.Equal(1, previous.Player);
            Assert.Equal(1, previous.Phase);
            archive.Remove(expected.Id);
            Assert.Null(archive.FindPrevious(current, report, 0, 1));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void Remembered_watch_skips_processed_logs_after_restart_but_reads_changes()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var archive = new CombatArchive(Path.Combine(root.FullName, "store"));
            Assert.Null(archive.WatchFolder);
            archive.WatchFolder = root.FullName;
            var path = Path.Combine(root.FullName, "fight.json");
            WriteReport(path, "2026-12-19 12:00:00 UTC");
            var watcher = new CombatInbox(archive, root.FullName, true);
            Assert.Equal(1, watcher.Scan().Imported);
            var reopened = new CombatArchive(Path.Combine(root.FullName, "store"));
            Assert.Equal(root.FullName, reopened.WatchFolder);
            var resumed = new CombatInbox(reopened, reopened.WatchFolder!, true);
            Assert.Equal(0, resumed.Scan().Imported);
            reopened.Remove(Assert.Single(reopened.ListReports()).Id);
            Assert.Equal(0, new CombatInbox(reopened, root.FullName, true).Scan().Imported);
            WriteReport(path, "2026-12-19 12:10:00 UTC", "Second player");
            Assert.Equal(1, resumed.Scan().Imported);
            Assert.Single(reopened.ListReports());
            reopened.WatchFolder = null;
            Assert.Null(archive.WatchFolder);
            Assert.True(File.Exists(path));
        }
        finally { root.Delete(true); }
    }
}
