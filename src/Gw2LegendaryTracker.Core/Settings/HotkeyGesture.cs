namespace Gw2LegendaryTracker.Core.Settings;

/// <summary>A global hotkey. <paramref name="VirtualKey"/> is a Win32 virtual-key code.</summary>
public sealed record HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    /// <summary>Ctrl+Alt+L, chosen to avoid colliding with common Guild Wars 2 bindings.</summary>
    public static HotkeyGesture Default { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x4C);

    /// <summary>Ctrl+Alt+K: "markeer hier" for a collection step, next to the overlay's Ctrl+Alt+L. It can be changed in the app.</summary>
    public static HotkeyGesture MarkDefault { get; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x4B);

    public bool IsValid => Modifiers != HotkeyModifiers.None && VirtualKey is > 0 and < 0xFF;
}
