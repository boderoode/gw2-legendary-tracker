namespace Gw2LegendaryTracker.Core.Settings;

public sealed record OverlaySettings
{
    public const double MinOpacity = 0.2;
    public const double MaxOpacity = 1.0;
    public const int MinVisibleMaterials = 1;
    public const int MaxVisibleMaterials = 20;

    /// <summary>Window bounds in device-independent pixels; <c>null</c> until the user has moved the overlay.</summary>
    public OverlayBounds? Bounds { get; init; }

    public double Opacity { get; init; } = 0.85;

    public bool IsExpanded { get; init; }

    /// <summary>Prevents dragging the overlay.</summary>
    public bool IsLocked { get; init; }

    /// <summary>Lets mouse input pass through the overlay to the window below.</summary>
    public bool IsClickThrough { get; init; }

    public bool ShowOnStartup { get; init; } = true;

    /// <summary>Hides the overlay automatically after this many seconds; <c>null</c> disables the behaviour.</summary>
    public int? AutoHideSeconds { get; init; }

    /// <summary>Number of materials in the compact overlay.</summary>
    public int VisibleMaterialCount { get; init; } = 5;

    /// <summary>In the expanded overlay: list only what is still missing.</summary>
    public bool ShowOnlyMissing { get; init; } = true;

    public HotkeyGesture ToggleHotkey { get; init; } = HotkeyGesture.Default;

    /// <summary>What the overlay shows (see <see cref="OverlayModes"/>); <c>null</c> for Legendaries.</summary>
    public string? Mode { get; init; }

    /// <summary>Saves the player's position as the place of the next collection step ("markeer hier").</summary>
    public HotkeyGesture MarkHotkey { get; init; } = HotkeyGesture.MarkDefault;

    /// <summary>Returns a copy with all numeric values clamped to their supported ranges.</summary>
    public OverlaySettings Normalize() => this with
    {
        Opacity = Math.Clamp(double.IsFinite(Opacity) ? Opacity : 0.85, MinOpacity, MaxOpacity),
        VisibleMaterialCount = Math.Clamp(VisibleMaterialCount, MinVisibleMaterials, MaxVisibleMaterials),
        AutoHideSeconds = AutoHideSeconds is > 0 ? AutoHideSeconds : null,
        ToggleHotkey = ToggleHotkey is { IsValid: true } ? ToggleHotkey : HotkeyGesture.Default,
        Mode = OverlayModes.IsKnown(Mode) ? Mode : null,
        MarkHotkey = CheckMarkHotkey(MarkHotkey) is null ? MarkHotkey : HotkeyGesture.MarkDefault,
    };

    /// <summary>Why a combination cannot be the "markeer hier" hotkey, or <c>null</c> when it can.</summary>
    public string? CheckMarkHotkey(HotkeyGesture? candidate)
    {
        if (candidate is not { IsValid: true })
        {
            return "Kies een combinatie met Ctrl, Alt of Shift en een gewone toets.";
        }

        return candidate == ToggleHotkey ? "Deze combinatie is al de sneltoets die de overlay toont en verbergt." : null;
    }
}

public sealed record OverlayBounds(double Left, double Top, double Width, double Height);

/// <summary>What the overlay shows, by the name stored in <see cref="OverlaySettings.Mode"/>.</summary>
public static class OverlayModes
{
    public const string Legendaries = "legendaries";

    public const string Masteries = "masteries";

    public const string Collections = "collections";

    public const string Dps = "dps";

    public static bool IsKnown(string? mode) => mode is Legendaries or Masteries or Collections or Dps;

    /// <summary>True when the overlay shows the mastery plan; anything else shows the Legendaries.</summary>
    public static bool IsMasteries(string? mode) => mode == Masteries;

    /// <summary>True when the overlay shows the collection route and the compass.</summary>
    public static bool IsCollections(string? mode) => mode == Collections;
}
