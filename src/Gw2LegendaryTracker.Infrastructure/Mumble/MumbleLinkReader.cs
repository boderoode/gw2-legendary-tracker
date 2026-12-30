using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Numerics;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Core.Collections;

namespace Gw2LegendaryTracker.Infrastructure.Mumble;

/// <summary>
/// The parts of the MumbleLink shared memory that Guild Wars 2 fills (the "LinkedMem" struct with the game's own
/// context). Offsets are fixed by the Mumble link plugin format and ArenaNet's documentation of the context.
/// </summary>
public static class MumbleLinkLayout
{
    /// <summary>The name of the shared memory the game writes to (it can be changed with the game's <c>-mumble</c> argument).</summary>
    public const string MapName = "MumbleLink";

    public const int Size = 5460;
    public const int Tick = 4;
    public const int AvatarPosition = 8;
    public const int Name = 44;
    public const int NameBytes = 512;
    public const int CameraFront = 568;
    public const int Identity = 592;
    public const int IdentityBytes = 512;
    public const int Context = 1108;
    public const int ContextMapId = Context + 28;
    public const int ContextUiState = Context + 48;
    public const int ContextPlayerX = Context + 60;
    public const int ContextPlayerY = Context + 64;
    public const int ContextProcessId = Context + 80;
    public const int ContextMountIndex = Context + 84;

    private static Vector3 VectorAt(ReadOnlySpan<byte> data) => new(
        BinaryPrimitives.ReadSingleLittleEndian(data), BinaryPrimitives.ReadSingleLittleEndian(data[4..]),
        BinaryPrimitives.ReadSingleLittleEndian(data[8..]));

    public static WorldCamera? ReadCamera(ReadOnlySpan<byte> memory)
    {
        if (memory.Length < Size || (BinaryPrimitives.ReadUInt32LittleEndian(memory[ContextUiState..]) & 1) != 0) return null;
        try
        {
            using var json = JsonDocument.Parse(Encoding.Unicode.GetString(memory.Slice(Identity, IdentityBytes)).Split('\0')[0]);
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("fov", out var field)
                || field.ValueKind != JsonValueKind.Number || !field.TryGetSingle(out var fov) || !(fov is > 0 and < MathF.PI)) return null;
            return new WorldCamera(VectorAt(memory[556..]), VectorAt(memory[CameraFront..]), VectorAt(memory[580..]),
                fov, BinaryPrimitives.ReadUInt32LittleEndian(memory[ContextProcessId..]));
        }
        catch (JsonException) { return null; }
    }

    public static GameProfession? ReadProfession(ReadOnlySpan<byte> memory)
    {
        if (memory.Length < Size) return null;
        var identity = Encoding.Unicode.GetString(memory.Slice(Identity, IdentityBytes)).Split('\0')[0];
        try
        {
            using var json = JsonDocument.Parse(identity);
            if (json.RootElement.ValueKind != JsonValueKind.Object) return null;
            int Value(string key) => json.RootElement.TryGetProperty(key, out var field) &&
                field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var value) ? value : -1;
            var profession = Value("profession");
            if (profession is < 1 or > 9) return null;
            return new GameProfession(profession, Value("spec"), Value("uisz"),
                BinaryPrimitives.ReadUInt32LittleEndian(memory[ContextProcessId..]),
                (BinaryPrimitives.ReadUInt32LittleEndian(memory[ContextUiState..]) & 1) != 0)
                { Mounted = memory[ContextMountIndex] != 0 };
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The game writes this name; other programs that use MumbleLink write their own.</summary>
    public const string GameName = "Guild Wars 2";

    /// <summary>The tick and the position in a copy of the shared memory; <c>null</c> when it is not the game's.</summary>
    public static (uint Tick, PlayerPosition Position)? Parse(ReadOnlySpan<byte> memory)
    {
        if (memory.Length < Size)
        {
            return null;
        }

        var name = Encoding.Unicode.GetString(memory.Slice(Name, NameBytes)).Split('\0')[0];
        if (!string.Equals(name, GameName, StringComparison.Ordinal))
        {
            return null;
        }

        var mapId = (int)BinaryPrimitives.ReadUInt32LittleEndian(memory[ContextMapId..]);
        int[] offsets = [AvatarPosition, AvatarPosition + 4, AvatarPosition + 8, CameraFront, CameraFront + 8, ContextPlayerX, ContextPlayerY];
        var values = new double[offsets.Length];
        for (var i = 0; i < offsets.Length; i++)
        {
            values[i] = BinaryPrimitives.ReadSingleLittleEndian(memory[offsets[i]..]);
        }

        if (mapId <= 0 || values.Any(v => !double.IsFinite(v)))
        {
            return null;
        }

        var tick = BinaryPrimitives.ReadUInt32LittleEndian(memory[Tick..]);
        return (tick, new PlayerPosition(mapId, values[5], values[6], values[0], values[1], values[2], values[3], values[4]));
    }
}

/// <summary>
/// Reads the player's position from the MumbleLink shared memory that Guild Wars 2 fills for voice-chat and overlay
/// tools. Like Blish HUD and TacO it creates that (empty) shared memory when no other program has; the game then writes
/// its position into it. This app only reads: it writes nothing into it and sends nothing to the game. A position that
/// has not changed tick for a while counts as stale (loading screen, character select, or the game was closed).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class MumbleLinkReader : IGameLink, IDisposable
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(3);

    private readonly TimeProvider _time;
    private readonly byte[] _buffer = new byte[MumbleLinkLayout.Size];
    private MemoryMappedFile? _file;
    private MemoryMappedViewAccessor? _view;
    private uint _lastTick;
    private DateTimeOffset _lastTickChange;

    public MumbleLinkReader(TimeProvider? time = null) => _time = time ?? TimeProvider.System;

    public GameProfession? ReadProfession() => Read().State == GameLinkState.Live
        ? MumbleLinkLayout.ReadProfession(_buffer) : null;

    // Read only from the same snapshot used for ReadProfession. Never persist or log the name.
    public string? CurrentCharacter()
    {
        var value = Encoding.Unicode.GetString(_buffer, MumbleLinkLayout.Identity, MumbleLinkLayout.IdentityBytes).Split('\0')[0];
        try
        {
            using var json = JsonDocument.Parse(value);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("name", out var name) &&
                name.ValueKind == JsonValueKind.String ? name.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    public bool? ReadCombatFlag() => Read().State == GameLinkState.Live
        ? (BinaryPrimitives.ReadUInt32LittleEndian(_buffer.AsSpan(MumbleLinkLayout.ContextUiState)) & 64) != 0
        : null;

    public WorldCamera? CurrentCamera() => MumbleLinkLayout.ReadCamera(_buffer);

    public GameLink Read()
    {
        if (!TryOpen())
        {
            return GameLink.NotRunning;
        }

        _view!.ReadArray(0, _buffer, 0, _buffer.Length);
        if (MumbleLinkLayout.Parse(_buffer) is not { } read)
        {
            return GameLink.NotRunning;
        }

        var now = _time.GetUtcNow();
        if (read.Tick != _lastTick)
        {
            _lastTick = read.Tick;
            _lastTickChange = now;
        }

        return now - _lastTickChange > StaleAfter
            ? new GameLink(GameLinkState.Stale, null)
            : new GameLink(GameLinkState.Live, read.Position);
    }

    public void Dispose()
    {
        _view?.Dispose();
        _file?.Dispose();
    }

    private bool TryOpen()
    {
        if (_view is not null)
        {
            return true;
        }

        try
        {
            // The game does not create the shared memory itself: it fills it once a program has made it, as Blish HUD,
            // TacO and Mumble do. Make it when it is not there yet; this app itself only reads from it.
            _file = MemoryMappedFile.CreateOrOpen(MumbleLinkLayout.MapName, MumbleLinkLayout.Size, MemoryMappedFileAccess.ReadWrite);
            _view = _file.CreateViewAccessor(0, MumbleLinkLayout.Size, MemoryMappedFileAccess.Read);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another program made it with other rights, or Windows refused: there is no position until that changes.
            _view?.Dispose();
            _view = null;
            _file?.Dispose();
            _file = null;
            return false;
        }
    }
}
