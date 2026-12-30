namespace Gw2LegendaryTracker.Core.Settings;

public sealed record AppSettings
{
    public SessionSettings Session { get; init; } = new();

    public OverlaySettings Overlay { get; init; } = new();

    /// <summary>Identifier of the Legendary the user last selected, or <c>null</c> if none.</summary>
    public string? SelectedLegendaryId { get; init; }

    /// <summary>The main tab the user last opened (see <see cref="MainTabs"/>), or <c>null</c> for the first one.</summary>
    public string? SelectedMainTab { get; init; }

    /// <summary>The collection journey the user last opened on the Collections tab (e.g. "Astralaria"), or <c>null</c>.</summary>
    public string? SelectedCollection { get; init; }
}

/// <summary>Manual guidance is independent of synced progress and the active tracker tab.</summary>
public sealed record SessionSettings(string? Activity = null, string Chapter = "", string Objective = "",
    int FractalLevel = 1, int RaidMap = 1062, string? Boss = null, bool FollowGame = true,
    IReadOnlyDictionary<string, string>? EncounterNotes = null);

/// <summary>The main tabs of the window, by the name stored in <see cref="AppSettings.SelectedMainTab"/>.</summary>
public static class MainTabs
{
    public const string Legendaries = "legendaries";

    public const string Masteries = "masteries";

    public const string Collections = "collections";

    public const string Account = "account";

    /// <summary>In the order the window shows them.</summary>
    public static IReadOnlyList<string> All { get; } = [Legendaries, Masteries, Collections, Account];

    /// <summary>The position of a stored tab; an unknown or missing name gives the first tab.</summary>
    public static int IndexOf(string? name) => name is null ? 0 : Math.Max(0, All.ToList().IndexOf(name));
}
