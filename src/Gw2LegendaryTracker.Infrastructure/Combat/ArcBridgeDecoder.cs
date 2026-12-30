using System.Buffers.Binary;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

/// <summary>Area callbacks only. Registration account strings are skipped.</summary>
public sealed class ArcBridgeDecoder
{
    private ushort _selfInstance;
    private ulong _selfAgent;

    private sealed record Member(ulong Id, ushort Instance, string? Name, int Group);
    private readonly Dictionary<ulong, Member> _players = [];
    private readonly Dictionary<ushort, Member> _owners = [];

    private void Remove(ulong id)
    {
        if (_players.Remove(id, out var old)) _owners.Remove(old.Instance);
        if (id == _selfAgent) _selfAgent = _selfInstance = 0;
    }

    private void Register(ulong id, ushort instance, string? name, int group, bool self)
    {
        if (id == 0 || instance == 0) return;
        Remove(id);
        if (_owners.TryGetValue(instance, out var previous)) Remove(previous.Id);
        if (self)
        {
            _selfAgent = id;
            _selfInstance = instance;
        }
        if (_players.Count < 256)
            _players[id] = _owners[instance] = new(id, instance, name, group);
    }

    public CombatSample? Decode(ReadOnlySpan<byte> payload) =>
        DecodeHit(payload) is { Actor: 0, Incoming: false } hit ? hit.Sample : null;

    public CombatHit? DecodeHit(ReadOnlySpan<byte> payload) => DecodeHit(payload, out _);

    public CombatHit? DecodeHit(ReadOnlySpan<byte> payload, out uint directSkill)
    {
        directSkill = 0;
        var reader = new FrameReader(payload);
        // Only area combat. Local combat (3) duplicates hits and has different sign conventions.
        if (reader.Byte() != 2)
        {
            return null;
        }

        if (!reader.Present())
        {
            var source = reader.Agent();
            var target = reader.Agent(false);
            if (source.Elite == 1) return null;
            if (source.Profession == 0) Remove(source.Id);
            else if (target.Id is > 0 and <= ushort.MaxValue && (target.Self || target.Profession is >= 1 and <= 9))
                Register(source.Id, (ushort)target.Id, source.Name, target.Team is > 0 and <= 15 ? (int)target.Team : 0, target.Self);
            return null;
        }

        var time = checked((long)reader.Unsigned());
        var agent = reader.Unsigned();
        var destination = reader.Unsigned();
        var value = reader.Signed();
        var buffDamage = reader.Signed();
        reader.Unsigned(); // barrier component already included in damage
        var skill = checked((uint)reader.Unsigned());
        var instance = checked((ushort)reader.Unsigned());
        reader.Unsigned();
        var master = checked((ushort)reader.Unsigned());
        reader.Unsigned();
        var flags = reader.Take(16);
        var state = flags[8];
        if (state > 2 || (state == 0 && (flags[0] != 1 || flags[3] != 0 || flags[4] != 0)))
        {
            return null;
        }

        var src = reader.Agent();
        var dst = reader.Agent(false);
        var name = reader.Text();
        var id = reader.Unsigned();
        if (reader.Unsigned() != 1 || reader.Remaining != 0)
        {
            throw new InvalidDataException("Unsupported ArcDPS combat revision.");
        }

        if (src.Self && master == 0)
        {
            _selfAgent = agent;
            _selfInstance = instance;
        }

        var personal = src.Self || (agent != 0 && agent == _selfAgent);
        if (state != 0)
        {
            if (state == 1 && master == 0 && value is >= 1 and <= 9 && destination <= 15)
                Register(agent, instance, src.Name ?? _players.GetValueOrDefault(agent)?.Name, (int)destination, personal);
            return personal && master == 0 ? new(new(time, state == 1 ? CombatKind.Enter : CombatKind.Exit, 0, id)) : null;
        }

        var condition = flags[1] != 0;
        var amount = condition ? buffDamage : value;
        if (amount <= 0 || (!condition && flags[2] > 2)) return null;
        var sample = new CombatSample(time, condition ? CombatKind.Condition : CombatKind.Strike, amount, id);
        var critical = !condition && flags[2] == 1;
        if (dst.Self || (destination != 0 && destination == _selfAgent))
            return new(sample, Skill: skill, Name: name, Critical: critical, Incoming: true);
        if (personal && master == 0 && !condition && agent != 0 && instance == _selfInstance)
            directSkill = skill;
        if (personal || (master != 0 && master == _selfInstance))
            return new(sample, Skill: skill, Name: name, Critical: critical);
        var actor = master != 0 ? _owners.GetValueOrDefault(master) : _players.GetValueOrDefault(agent);
        if (actor == null || (master == 0 && actor.Instance != instance)) return null;
        return new(sample, actor.Id, actor.Name, skill, name, critical, Group: actor.Group);
    }

    private ref struct FrameReader(ReadOnlySpan<byte> bytes)
    {
        private ReadOnlySpan<byte> _remaining = bytes;
        public readonly int Remaining => _remaining.Length;

        public ReadOnlySpan<byte> Take(int length)
        {
            if ((uint)length > (uint)_remaining.Length)
            {
                throw new InvalidDataException("Incomplete bridge event.");
            }

            var data = _remaining[..length];
            _remaining = _remaining[length..];
            return data;
        }

        public byte Byte() => Take(1)[0];

        public bool Present() => Byte() switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidDataException("Invalid optional field."),
        };

        public ulong Unsigned() => Byte() switch
        {
            < 251 and var small => small,
            251 => BinaryPrimitives.ReadUInt16LittleEndian(Take(2)),
            252 => BinaryPrimitives.ReadUInt32LittleEndian(Take(4)),
            253 => BinaryPrimitives.ReadUInt64LittleEndian(Take(8)),
            _ => throw new InvalidDataException("Invalid variable length integer."),
        };

        public int Signed()
        {
            var bits = checked((uint)Unsigned());
            return (int)(bits >> 1) ^ -(int)(bits & 1);
        }

        public string? Text(bool read = true)
        {
            if (!Present()) return null;
            var raw = Take(checked((int)Unsigned()));
            if (!read || raw.Length > 512) return null;
            var end = raw.IndexOf((byte)0);
            var text = System.Text.Encoding.UTF8.GetString(end < 0 ? raw : raw[..end]).Trim();
            return text.Length == 0 || text.StartsWith(':') || text.Any(char.IsControl) ? null : text;
        }

        public (ulong Id, ulong Profession, ulong Elite, bool Self, ulong Team, string? Name) Agent(bool readName = true)
        {
            if (!Present()) return default;
            var name = Text(readName);
            return (Unsigned(), Unsigned(), Unsigned(), Unsigned() != 0, Unsigned(), name);
        }
    }
}
