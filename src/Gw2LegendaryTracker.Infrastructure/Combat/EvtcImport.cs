using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

/// <summary>Conservative EVTC revision 1 projection. No reconstruction of boon stacks or boss phases.</summary>
internal static class EvtcImport
{
    private sealed class Totals
    {
        public long Damage;
        public int Hits;
        public int Crit;
        public int Blocked;
        public int Evaded;
        public int Absorbed;
        public int Missed;
        public long CritDamage;
        public int Min = int.MaxValue;
        public int Max;

        public void Add(int amount, byte result)
        {
            switch (result)
            {
                case 3: Blocked++; return;
                case 4: Evaded++; return;
                case 6: Absorbed++; return;
                case 7: Missed++; return;
            }
            Damage += amount;
            Hits++;
            if (result == 1) { Crit++; CritDamage += amount; }
            Min = Math.Min(Min, amount);
            Max = Math.Max(Max, amount);
        }
    }

    private sealed class Actor(string name, string profession)
    {
        public string Name => name;
        public Dictionary<(uint, bool), Totals> Outgoing { get; } = [];
        public Dictionary<(uint, bool), Totals> Incoming { get; } = [];
        public Dictionary<int, long> Seconds { get; } = [];

        public object Export(int duration)
        {
            var damage = Outgoing.Values.Sum(x => x.Damage);
            var series = new long[(duration + 999) / 1000 + 1];
            for (var i = 1; i < series.Length; i++)
                series[i] = series[i - 1] + Seconds.GetValueOrDefault(i - 1);
            return new
            {
                name = Name, profession, dpsAll = new[] { new { damage, dps = damage * 1000d / duration } },
                defenses = new[] { new { damageTaken = Incoming.Values.Sum(x => x.Damage) } },
                totalDamageDist = new[] { Rows(Outgoing) }, totalDamageTaken = new[] { Rows(Incoming) },
                damage1S = new[] { series },
            };
        }

        private static IEnumerable<object> Rows(Dictionary<(uint, bool), Totals> table) =>
            table.OrderBy(x => x.Key).Select(x => new
            {
                id = x.Key.Item1, indirectDamage = x.Key.Item2, totalDamage = x.Value.Damage,
                hits = x.Value.Hits + x.Value.Blocked + x.Value.Evaded + x.Value.Absorbed + x.Value.Missed,
                blocked = x.Value.Blocked, evaded = x.Value.Evaded, invulned = x.Value.Absorbed, missed = x.Value.Missed,
                connectedHits = x.Value.Hits, crit = x.Value.Crit,
                critDamage = x.Value.CritDamage, min = x.Value.Min, max = x.Value.Max,
            });
    }

    private static string Name(ReadOnlySpan<byte> raw)
    {
        var index = raw.IndexOf((byte)0);
        return Encoding.UTF8.GetString(index < 0 ? raw : raw[..index]);
    }

    public static byte[] Unpack(byte[] bytes, int limit)
    {
        if (bytes.AsSpan().StartsWith("PK"u8))
        {
            using var input = new MemoryStream(bytes);
            using var zip = new ZipArchive(input);
            if (zip.Entries.Count != 1 || zip.Entries[0].Length is 0 || zip.Entries[0].Length > limit)
                throw new InvalidDataException("Expected one bounded EVTC file.");
            using var stream = zip.Entries[0].Open();
            bytes = new byte[zip.Entries[0].Length];
            stream.ReadExactly(bytes);
        }

        if (bytes.Length < 24 || !bytes.AsSpan().StartsWith("EVTC"u8))
            throw new InvalidDataException("Expected an EVTC log.");
        return bytes;
    }

    public static byte[] ConvertFile(byte[] bytes)
    {
        var raw = bytes.AsSpan();
        if (raw.Length < 24 || !raw.StartsWith("EVTC"u8) || raw[12] != 1)
            throw new InvalidDataException("Expected EVTC revision 1.");
        var species = BinaryPrimitives.ReadUInt16LittleEndian(raw[13..]);
        var boss = $"Encounter {species}";
        var players = new Dictionary<ulong, Actor>();
        var agents = BinaryPrimitives.ReadUInt32LittleEndian(raw[16..]);
        if (agents > (raw.Length - 24) / 96) throw new InvalidDataException("Invalid agent table.");
        raw = raw[20..];
        string[] professions = ["Unknown", "Guardian", "Warrior", "Engineer", "Ranger", "Thief", "Elementalist", "Mesmer", "Necromancer", "Revenant"];
        for (var i = 0; i < agents; i++, raw = raw[96..])
        {
            var profession = BinaryPrimitives.ReadUInt32LittleEndian(raw[8..]);
            var elite = BinaryPrimitives.ReadUInt32LittleEndian(raw[12..]);
            // The four alignment bytes are after the 64-byte name.
            if (elite == uint.MaxValue && profession == species) boss = Name(raw.Slice(28, 64));
            if (elite == uint.MaxValue || profession is < 1 or > 9) continue;
            if (players.Count >= 100) throw new InvalidDataException("Report too large.");
            players[BinaryPrimitives.ReadUInt64LittleEndian(raw)] = new(Name(raw.Slice(28, 64)), professions[profession]);
        }

        var skills = BinaryPrimitives.ReadUInt32LittleEndian(raw);
        raw = raw[4..];
        if (skills > Math.Min(raw.Length / 68, 50000)) throw new InvalidDataException("Invalid skill table.");
        var skillMap = new Dictionary<string, object>();
        var buffMap = new Dictionary<string, object>();
        for (var i = 0; i < skills; i++, raw = raw[68..])
        {
            var id = BinaryPrimitives.ReadUInt32LittleEndian(raw);
            var skill = new { name = Name(raw.Slice(4, 64)) };
            skillMap[$"s{id}"] = skill;
            buffMap[$"b{id}"] = skill;
        }

        if (raw.Length % 64 != 0 || players.Count == 0) throw new InvalidDataException("Incomplete EVTC.");
        long start = long.MaxValue, end = 0;
        var date = "";
        ulong pov = 0;
        for (var e = raw; !e.IsEmpty; e = e[64..])
        {
            var time = BinaryPrimitives.ReadInt64LittleEndian(e);
            if (e[56] == 9)
            {
                var unix = BinaryPrimitives.ReadUInt32LittleEndian(e[24..]);
                if (unix > 0) date = DateTimeOffset.FromUnixTimeSeconds(unix).ToString("u", CultureInfo.InvariantCulture);
            }
            if (e[56] == 13) pov = BinaryPrimitives.ReadUInt64LittleEndian(e[8..]);
            if (e[56] is not (0 or 1 or 2 or 9 or 10) || time <= 0) continue;
            start = Math.Min(start, time);
            end = Math.Max(end, time);
        }

        if (start >= end || end - start > 7200000) throw new InvalidDataException("Unsupported encounter length.");
        var duration = (int)(end - start);
        var rows = 0;
        for (var e = raw; !e.IsEmpty; e = e[64..])
        {
            if (e[56] != 0 || e[48] != 1 || e[51] != 0 || e[52] != 0) continue;
            var indirect = e[49] != 0;
            var amount = BinaryPrimitives.ReadInt32LittleEndian(e[(indirect ? 28 : 24)..]);
            var time = BinaryPrimitives.ReadInt64LittleEndian(e);
            var result = indirect ? (byte)0 : e[50];
            if (time < start || time > end) continue;
            if (result is 3 or 4 or 6 or 7) amount = 0;
            else if (result > 2 || amount <= 0) continue;
            var key = (BinaryPrimitives.ReadUInt32LittleEndian(e[36..]), indirect);
            for (var side = 0; side < 2; side++)
            {
                var address = BinaryPrimitives.ReadUInt64LittleEndian(e[(8 + side * 8)..]);
                if (!players.TryGetValue(address, out var actor)) continue;
                var table = side == 0 ? actor.Outgoing : actor.Incoming;
                if (!table.TryGetValue(key, out var total))
                {
                    if (++rows > 50000) throw new InvalidDataException("Too many damage rows.");
                    table[key] = total = new();
                }
                total.Add(amount, result);
                if (side == 0)
                {
                    var second = (int)Math.Min(time - start, duration - 1) / 1000;
                    actor.Seconds[second] = actor.Seconds.GetValueOrDefault(second) + amount;
                }
            }
        }

        if (rows == 0) throw new InvalidDataException("No attributed damage found.");
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            fightName = boss, timeStartStd = date, recordedBy = players.GetValueOrDefault(pov)?.Name,
            evtcSource = System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),
            phases = new[] { new { name = "Log interval", start = 0, end = duration } },
            players = players.Values.Select(p => p.Export(duration)), skillMap, buffMap,
        });
    }
}
