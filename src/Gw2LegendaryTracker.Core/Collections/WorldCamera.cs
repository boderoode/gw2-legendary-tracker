using System.Numerics;

namespace Gw2LegendaryTracker.Core.Collections;

public readonly record struct WorldCamera(Vector3 Eye, Vector3 Front, Vector3 Up, float VerticalFov, uint ProcessId)
{
    public Vector2? Project(Vector3 point, float width, float height)
    {
        var relative = point - Eye;
        var forward = Vector3.Normalize(Front);
        var right = Vector3.Normalize(Vector3.Cross(Up, forward));
        var depth = Vector3.Dot(relative, forward);
        if (!(depth > 0.1f && VerticalFov is > 0 and < MathF.PI)) return null;
        var scale = height / (2 * depth * MathF.Tan(VerticalFov / 2));
        var x = width / 2 + scale * Vector3.Dot(relative, right);
        var y = height / 2 - scale * Vector3.Dot(relative, Vector3.Cross(forward, right));
        return x >= 0 && x <= width && y >= 0 && y <= height ? new Vector2(x, y) : null;
    }

    public static Vector3? Target(PlayerPosition player, StepLocation location)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(location);
        if (!location.HasPoint || location.MapId != player.MapId) return null;
        return new Vector3(
            (float)(player.XMeters + (location.X!.Value - player.ContinentX) * WorldMap.MetersPerUnit),
            (float)(location.Height ?? player.Height),
            (float)(player.ZMeters + (player.ContinentY - location.Y!.Value) * WorldMap.MetersPerUnit));
    }
}
