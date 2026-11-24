namespace Gw2LegendaryTracker.Core.Collections;

public enum GameLinkState
{
    /// <summary>Guild Wars 2 is not running, or has not shared its position yet.</summary>
    NotRunning,

    /// <summary>The game shares no new position (loading screen, character select, or it was closed).</summary>
    Stale,

    Live,
}

/// <summary>
/// Where the player is, as Guild Wars 2 shares it through MumbleLink (the app only reads it; nothing is sent to the game).
/// </summary>
/// <param name="ContinentX">Continent coordinates, the same as <c>/v2/continents</c> and the wiki use.</param>
/// <param name="XMeters">The map's own space in meters (x east, z north), as marker packs and own marks store it.</param>
/// <param name="CameraFrontX">The camera's direction in map space, east component.</param>
/// <param name="CameraFrontZ">The camera's direction in map space, north component.</param>
public sealed record PlayerPosition(
    int MapId,
    double ContinentX,
    double ContinentY,
    double XMeters,
    double Height,
    double ZMeters,
    double CameraFrontX,
    double CameraFrontZ)
{
    public PlayerPose ToPose()
    {
        var heading = PlayerPose.HeadingFromCamera(CameraFrontX, CameraFrontZ);
        return new PlayerPose(MapId, ContinentX, ContinentY, heading.X, heading.Y, Height);
    }

    public RouteStart ToRouteStart() => new(MapId, ContinentX, ContinentY);

    public OwnMark ToMark(int achievementId, int bit, DateTimeOffset now) => new(achievementId, bit, MapId, XMeters, Height, ZMeters, now);
}

/// <summary>What the game shares right now; <see cref="Position"/> is <c>null</c> unless <see cref="State"/> is live.</summary>
public sealed record GameLink(GameLinkState State, PlayerPosition? Position)
{
    public static GameLink NotRunning { get; } = new(GameLinkState.NotRunning, null);
}

/// <summary>Reads the player's position from the game.</summary>
public interface IGameLink
{
    GameLink Read();
}
