using System.Buffers.Binary;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.Tests;

public sealed class PersonalMeterTests
{
    [Fact]
    public void Practice_matches_only_direct_self_strikes()
    {
        var decoder = new ArcBridgeDecoder();
        decoder.DecodeHit(Event(), out var direct);
        Assert.Equal(1u, direct);
        foreach (var frame in new[] { Event(self: false, master: 13), Event(condition: true),
            Event(self: false), Event(activation: 1), Event(state: 1), Event(channel: 3), Event(damage: 0) })
        {
            decoder.DecodeHit(frame, out var other);
            Assert.Equal(0u, other);
        }
    }

    [Fact]
    public void Area_events_count_only_personal_enemy_damage_and_owned_pets()
    {
        var decoder = new ArcBridgeDecoder();
        Assert.Equal(new CombatSample(1000, CombatKind.Strike, 8500, 5), decoder.Decode(Event()));
        Assert.Equal(new CombatSample(1000, CombatKind.Condition, 150, 5), decoder.Decode(Event(condition: true)));
        Assert.Null(decoder.Decode(Event(self: false)));
        Assert.Equal(8500, decoder.Decode(Event(self: false, master: 13))?.Amount);
        Assert.Null(decoder.Decode(Event(self: false, master: 49)));
        Assert.Null(decoder.Decode(Event(affinity: 0)));
        Assert.Null(decoder.Decode(Event(activation: 1)));
        Assert.Null(decoder.Decode(Event(remove: 1)));
        Assert.Null(decoder.Decode(Event(state: 7)));
        Assert.Null(decoder.Decode(Event(channel: 3)));
        Assert.Null(decoder.Decode([4, 1, 2]));
        Assert.Null(decoder.Decode(Event(damage: -10)));
        Assert.Null(decoder.Decode(Event(condition: true, tick: 0)));
    }

    [Fact]
    public void Registration_associates_an_unflagged_source_and_its_pets()
    {
        var decoder = new ArcBridgeDecoder();
        Assert.Null(decoder.Decode([2, 0, 1, 0, 73, 1, 0, 0, 0, 1, 0, 13, 1, 0, 1, 0, 0, 0, 1]));
        Assert.NotNull(decoder.Decode(Event(self: false, master: 13)));
        Assert.NotNull(decoder.Decode(Event(self: false, agent: 73)));
        Assert.Null(decoder.Decode([2, 0, 1, 0, 73, 0, 0, 0, 0, 0, 0, 0, 1]));
        Assert.Null(decoder.Decode(Event(self: false, master: 13)));
    }

    [Fact]
    public void Meter_advances_between_events_and_freezes_at_the_actual_exit()
    {
        var meter = new PersonalMeter();
        meter.Add(new(1000, CombatKind.Enter, 0, 1), 10000);
        meter.Add(new(2000, CombatKind.Strike, 4000, 2), 11000);
        meter.Add(new(2000, CombatKind.Strike, 4000, 2), 11001);
        meter.Add(new(1800, CombatKind.Condition, 1000, 3), 11002);
        Assert.Equal(2500, meter.Read(12000).Dps);
        meter.Add(new(5000, CombatKind.Exit, 0, 4), 14000);
        var last = meter.Read(90000);
        Assert.False(last.InCombat);
        Assert.Equal(1250, last.Dps);
        Assert.Equal(0.8, last.StrikeShare);
        meter.Add(new(7000, CombatKind.Enter, 0), 16000);
        Assert.Equal(0, meter.Read(16000).Total);
        meter.Add(new(7100, CombatKind.Strike, 50), 16100);
        meter.Reset();
        Assert.Equal(default, meter.Read(17000));
    }

    [Fact]
    public void Fresh_enter_after_missing_exit_discards_previous_damage()
    {
        var meter = new PersonalMeter();
        meter.Add(new(1000, CombatKind.Enter, 0), 0);
        meter.Add(new(1500, CombatKind.Strike, 2000), 500);
        meter.Add(new(5000, CombatKind.Enter, 0), 4000);
        meter.Add(new(1600, CombatKind.Strike, 3000), 4100);
        meter.Add(new(6000, CombatKind.Condition, 500), 5000);
        Assert.Equal(new DamageReading(0, 500, 1000, true), meter.Read(5000));
    }

    [Fact]
    public void Missing_enter_starts_at_first_hit_and_idle_time_ends_incomplete_fights()
    {
        var meter = new PersonalMeter();
        meter.Add(new(1000, CombatKind.Strike, 1200), 10);
        meter.Add(new(4000, CombatKind.Condition, 300), 3010);
        Assert.True(meter.Read(3010).InCombat);
        Assert.Equal(500, meter.Read(3010).Dps);
        Assert.False(meter.Read(18010).InCombat);
        meter.Add(new(20000, CombatKind.Strike, 200), 19010);
        Assert.Equal(200, meter.Read(19010).Total);
    }

    [Fact]
    public async Task Framed_stream_works_with_fragmented_reads_and_no_duplicate_local_hits()
    {
        using var stream = new FragmentedStream();
        foreach (var payload in new[] { Event(state: 1, id: 1), Event(), Event(channel: 3), Event(condition: true, id: 6), Event(state: 2, id: 7, time: 3000) })
        {
            var prefix = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(prefix, payload.Length);
            stream.Write(prefix);
            stream.Write(payload);
        }

        stream.Position = 0;
        var feed = new ArcBridge();
        await Assert.ThrowsAsync<EndOfStreamException>(() => feed.ReceiveAsync(stream, CancellationToken.None));
        Assert.Equal(new DamageReading(8500, 150, 2000, false), feed.Meter.Read(Environment.TickCount64));
        Assert.True(feed.Strikes.Matches(1, -1, Environment.TickCount64));
        await using var api = new TyriaCombatApi(new CombatArchive("unused-test-archive"),
            () => new("ArcDPS bridge", "Test", feed.Meter.Read(Environment.TickCount64), false));
        await api.StartAsync();
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false });
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", api.Token);
        var result = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
            await client.GetStringAsync(new Uri(api.Address + "/combat/live")));
        Assert.Equal(4325, result.GetProperty("reading").GetProperty("dps").GetDouble());
        Assert.Equal(0xc001, ArcBridge.PortFor(0x4000));
        Assert.Equal(OverlayModes.Dps, new OverlaySettings { Mode = OverlayModes.Dps }.Normalize().Mode);
    }

    [Fact]
    public async Task Malformed_lengths_and_truncated_frames_are_rejected()
    {
        using var stream = new MemoryStream([0xff, 0xff, 0xff, 0xff]);
        var feed = new ArcBridge();
        await Assert.ThrowsAsync<InvalidDataException>(() => feed.ReceiveAsync(stream, CancellationToken.None));
        var decoder = new ArcBridgeDecoder();
        Assert.Throws<InvalidDataException>(() => decoder.Decode([2, 1, 251]));
        Assert.Throws<InvalidDataException>(() => decoder.Decode([2, 2]));
    }

    [Fact]
    public void Roster_attributes_registered_players_pets_and_damage_taken_without_leaking_account_names()
    {
        var decoder = new ArcBridgeDecoder();
        decoder.DecodeHit(Event());
        decoder.DecodeHit([2,0,1,1,3,66,111,98,99,1,0,0,0,1,1,4,58,65,66,67,17,1,0,0,3,0,0,1]);
        var strike = Event(self: false);
        strike[15] = 17;
        strike[21] = 1;
        var hit = decoder.DecodeHit([..strike[..^3],1,3,66,111,119,5,1]);
        Assert.Equal("Bob", hit?.Character);
        Assert.Equal("Bow", hit?.Name);
        Assert.True(hit?.Critical);
        Assert.Equal(3, hit?.Group);
        Assert.Equal(99UL, decoder.DecodeHit(Event(self: false, agent: 78, master: 17))?.Actor);
        var incoming = Event(self: false, agent: 85);
        incoming[6] = 42;
        Assert.True(decoder.DecodeHit(incoming)?.Incoming);
        decoder.DecodeHit([2,0,1,0,99,0,0,0,0,0,0,0,1]);
        Assert.Null(decoder.DecodeHit(Event(self: false, agent: 78, master: 17)));
    }

    [Fact]
    public void Ranked_skills_and_personal_incoming_round_trip_through_archive()
    {
        var meter = new PersonalMeter();
        meter.Add(new(1000, CombatKind.Enter, 0), 0);
        var hit = new CombatHit(new(1100, CombatKind.Strike, 200, 1), Skill: 44, Name: "Shot", Critical: true);
        meter.Record(hit, 100);
        meter.Record(hit, 100);
        meter.Record(hit with { Sample = new(1200, CombatKind.Strike, 100, 2), Critical = false }, 200);
        meter.Record(new(new(2000, CombatKind.Condition, 50), Skill: 44, Name: "Burn", Critical: true), 1000);
        meter.Record(new(new(2500, CombatKind.Strike, 80), Name: "Wave", Incoming: true), 1500);
        meter.Record(new(new(2600, CombatKind.Strike, 1000), 42, "Ally", 55, "Slash"), 1600);
        meter.Add(new(3000, CombatKind.Exit, 0), 2000);
        meter.Record(new(new(3100, CombatKind.Strike, 5000), 42, "Ally"), 2100);
        var fight = meter.Snapshot(2200);
        Assert.Equal(350, fight.Reading.Total);
        Assert.Equal(500, fight.Rate(fight.Players[0].Total));
        var player = fight.Players[1];
        Assert.Equal(80, player.Received);
        Assert.Equal(0.5, player.Skills[0].CritRate);
        Assert.Null(player.Skills[1].CritRate);
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var archive = new CombatArchive(folder.FullName);
            var report = archive.Load(archive.SaveFight(fight, DateTimeOffset.UtcNow).Id);
            Assert.True(report.IsBridge);
            Assert.Equal(1, report.Recorder);
            var analysis = report.Analyze(report.Recorder, 0, 0);
            Assert.Equal("Wave", Assert.Single(analysis.Incoming).Name);
            Assert.Equal(80, Assert.Single(analysis.Opportunities).Value);
            Assert.Empty(report.Analyze(0, 0, 0).Opportunities);
            Assert.Equal("Shot", analysis.Skills[0].Name);
            Assert.Equal("Burn", analysis.Skills[1].Name);
            Assert.Equal("175", analysis.Dps);
            Assert.Empty(report.Analyze(0, 0, 0).Incoming);
        }
        finally { folder.Delete(true); }
        meter.Add(new(4000, CombatKind.Enter, 0), 3000);
        Assert.Empty(meter.Snapshot(3000).Players);
    }

    [Fact]
    public void Personal_timeline_keeps_late_hits_in_the_right_second_and_excludes_allies()
    {
        var meter = new PersonalMeter();
        meter.Add(new(1000, CombatKind.Enter, 0), 0);
        meter.Add(new(1100, CombatKind.Strike, 20), 100);
        meter.Record(new(new(2000, CombatKind.Strike, 300), 5, "Ally"), 1000);
        meter.Add(new(6000, CombatKind.Exit, 0), 5000);
        var first = meter.Snapshot(5000);
        meter.Add(new(6000, CombatKind.Condition, 50), 5100);
        var last = meter.Snapshot(5100);
        Assert.Equal(20, first.Players.Single(p => p.Actor == 0).Total);
        Assert.Equal(new long[] { 0, 20, 20, 20, 20, 70 }, last.Timeline);
        Assert.Equal(70, last.Players.Single(p => p.Actor == 0).Total);
        meter.Reset();
        Assert.Empty(meter.Snapshot(5200).Players);
    }

    private sealed class FragmentedStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => base.ReadAsync(buffer[..Math.Min(buffer.Length, 3)], cancellationToken);
    }

    private static byte[] Event(byte channel = 2, byte state = 0, byte affinity = 1, byte id = 5,
        bool condition = false, bool self = true, byte master = 0, byte activation = 0, byte remove = 0,
        short damage = 8500, short tick = 150, ushort time = 1000, byte agent = 42)
    {
        // Fixed-width marker 251 with little-endian payload. Signed amounts use zigzag encoding.
        var value = (ushort)((damage << 1) ^ (damage >> 15));
        var buff = (ushort)((tick << 1) ^ (tick >> 15));
        var source = self ? agent : agent == 42 ? (byte)99 : agent;
        return [
            channel, 1, 251, (byte)time, (byte)(time >> 8), source, 33,
            251, (byte)value, (byte)(value >> 8), 251, (byte)buff, (byte)(buff >> 8),
            0, 1, 13, 44, master, 0,
            affinity, (byte)(condition ? 1 : 0), 0, activation, remove, 0, 0, 0, state, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 3, 65, 66, 67, source, 1, 0, (byte)(self ? 1 : 0), 0,
            0, 0, id, 1,
        ];
    }
}
