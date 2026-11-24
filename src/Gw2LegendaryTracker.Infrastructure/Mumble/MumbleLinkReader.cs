using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using System.Text;
using Gw2LegendaryTracker.Core.Collections;

namespace Gw2LegendaryTracker.Infrastructure.Mumble;

/// <summary>
/// The parts of the MumbleLink shared memory that Guild Wars 2 fills (the "LinkedMem" struct with the game's own
/// context). Offsets are fixed by the Mumble link plugin format and ArenaNet's documentation of the context.
/// </summary>
public static class MumbleLinkLayout
{
    public const int Size = 5460;
    public const int Tick = 4;
    public const int AvatarPosition = 8;
    public const int Name = 44;
    public const int NameBytes = 512;
    public const int CameraFront = 568;
    public const int Context = 1108;
    public const int ContextMapId = Context + 28;
    public const int ContextPlayerX = Context + 60;
    public const int ContextPlayerY = Context + 64;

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
/// Reads the player's position from the MumbleLink shared memory that Guild Wars 2 publishes for voice-chat and overlay
/// tools. Read only: nothing is written to it and nothing is sent to the game. A position that has not changed tick for
/// a while counts as stale (loading screen, character select, or the game was closed).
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
            _file = MemoryMappedFile.OpenExisting("MumbleLink", MemoryMappedFileRights.Read);
            _view = _file.CreateViewAccessor(0, MumbleLinkLayout.Size, MemoryMappedFileAccess.Read);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException)
        {
            // The game (or another MumbleLink program) has not created the shared memory yet.
            _file?.Dispose();
            _file = null;
            return false;
        }
    }
}
