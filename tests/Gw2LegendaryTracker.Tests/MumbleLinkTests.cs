using System.Buffers.Binary;
using System.Text;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Infrastructure.Mumble;

namespace Gw2LegendaryTracker.Tests;

public sealed class MumbleLinkTests
{
    /// <summary>A copy of the shared memory as the game fills it, with the values measured in Lion's Arch.</summary>
    private static byte[] Memory(string name = "Guild Wars 2", int mapId = 50, float playerX = 48855.5f, uint tick = 349704)
    {
        var memory = new byte[MumbleLinkLayout.Size];
        BinaryPrimitives.WriteUInt32LittleEndian(memory.AsSpan(MumbleLinkLayout.Tick), tick);
        void Float(int offset, float value) => BinaryPrimitives.WriteSingleLittleEndian(memory.AsSpan(offset), value);
        Float(MumbleLinkLayout.AvatarPosition, -180.7f);
        Float(MumbleLinkLayout.AvatarPosition + 4, 18.1f);
        Float(MumbleLinkLayout.AvatarPosition + 8, 323.7f);
        Float(MumbleLinkLayout.CameraFront, 0.94f);
        Float(MumbleLinkLayout.CameraFront + 4, -0.34f);
        Float(MumbleLinkLayout.CameraFront + 8, 0.02f);
        Encoding.Unicode.GetBytes(name).CopyTo(memory, MumbleLinkLayout.Name);
        BinaryPrimitives.WriteUInt32LittleEndian(memory.AsSpan(MumbleLinkLayout.ContextMapId), (uint)mapId);
        Float(MumbleLinkLayout.ContextPlayerX, playerX);
        Float(MumbleLinkLayout.ContextPlayerY, 30956.9f);
        return memory;
    }

    [Fact]
    public void The_games_position_is_read_from_the_shared_memory()
    {
        var (tick, position) = MumbleLinkLayout.Parse(Memory())!.Value;

        Assert.Equal(349704u, tick);
        Assert.Equal(50, position.MapId);
        Assert.Equal(48855.5, position.ContinentX, 1);
        Assert.Equal(30956.9, position.ContinentY, 1);
        Assert.Equal((-180.7, 18.1, 323.7), (Math.Round(position.XMeters, 1), Math.Round(position.Height, 1), Math.Round(position.ZMeters, 1)));
        Assert.Equal((0.94, 0.02), (Math.Round(position.CameraFrontX, 2), Math.Round(position.CameraFrontZ, 2)));
    }

    [Fact]
    public void The_position_becomes_a_compass_pose_a_route_start_and_a_mark()
    {
        var position = MumbleLinkLayout.Parse(Memory())!.Value.Position;

        var pose = position.ToPose();
        var mark = position.ToMark(2571, 3, DateTimeOffset.UnixEpoch);

        Assert.Equal((0.94, -0.02), (Math.Round(pose.HeadingX, 2), Math.Round(pose.HeadingY, 2)));
        Assert.Equal(new RouteStart(50, position.ContinentX, position.ContinentY), position.ToRouteStart());
        Assert.Equal((2571, 3, 50), (mark.AchievementId, mark.Bit, mark.MapId));
        Assert.Equal(position.XMeters, mark.XMeters);
    }

    [Theory]
    [InlineData("Another program", 50)]
    [InlineData("Guild Wars 2", 0)]
    public void Memory_that_is_not_the_games_or_has_no_map_gives_nothing(string name, int mapId) =>
        Assert.Null(MumbleLinkLayout.Parse(Memory(name, mapId)));

    [Fact]
    public void A_short_or_broken_copy_gives_nothing()
    {
        Assert.Null(MumbleLinkLayout.Parse(new byte[100]));
        Assert.Null(MumbleLinkLayout.Parse(Memory(playerX: float.NaN)));
    }

    [Fact]
    public void The_mark_hotkey_has_a_default_and_bad_values_fall_back_to_it()
    {
        Assert.Equal(HotkeyGesture.MarkDefault, new OverlaySettings().MarkHotkey);
        Assert.Equal(HotkeyGesture.MarkDefault, new OverlaySettings { MarkHotkey = new HotkeyGesture(HotkeyModifiers.None, 0x4D) }.Normalize().MarkHotkey);
        Assert.NotEqual(HotkeyGesture.Default, HotkeyGesture.MarkDefault);
    }

    [Fact]
    public void The_overlay_knows_the_collections_mode()
    {
        Assert.True(OverlayModes.IsCollections(new OverlaySettings { Mode = OverlayModes.Collections }.Normalize().Mode));
        Assert.False(OverlayModes.IsMasteries(OverlayModes.Collections));
    }
}

public sealed class MarkHotkeyTests
{
    [Fact]
    public void The_default_is_ctrl_alt_k_next_to_the_overlay_hotkey() =>
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x4B), new OverlaySettings().MarkHotkey);

    [Fact]
    public void A_combination_without_modifier_or_equal_to_the_overlay_hotkey_is_refused()
    {
        var settings = new OverlaySettings();

        Assert.Null(settings.CheckMarkHotkey(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x4D)));
        Assert.NotNull(settings.CheckMarkHotkey(new HotkeyGesture(HotkeyModifiers.None, 0x4D)));
        Assert.NotNull(settings.CheckMarkHotkey(null));
        Assert.Contains("overlay", settings.CheckMarkHotkey(HotkeyGesture.Default)!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stored_mark_hotkey_equal_to_the_overlay_hotkey_falls_back_to_the_default() =>
        Assert.Equal(HotkeyGesture.MarkDefault, new OverlaySettings { MarkHotkey = HotkeyGesture.Default }.Normalize().MarkHotkey);
}
