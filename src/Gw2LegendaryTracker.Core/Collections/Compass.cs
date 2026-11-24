using System.Globalization;

namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>Where the player is and looks, in continent coordinates (x east, y south), from MumbleLink.</summary>
/// <param name="HeadingX">The camera's direction, east component.</param>
/// <param name="HeadingY">The camera's direction, south component.</param>
/// <param name="Height">The character's height in meters, as MumbleLink reports it.</param>
public sealed record PlayerPose(int MapId, double X, double Y, double HeadingX, double HeadingY, double Height)
{
    /// <summary>MumbleLink's camera front is in map space (x east, z north); the continent's y grows southwards.</summary>
    public static (double X, double Y) HeadingFromCamera(double frontX, double frontZ) => (frontX, -frontZ);
}

/// <param name="AngleDegrees">Clockwise from where the camera looks: 0 ahead, 90 right, 180 behind, -90 left.</param>
/// <param name="HeightDifference">Meters the target is higher (positive) or lower; only when the target's height is known.</param>
public sealed record CompassReading(bool OnSameMap, double? AngleDegrees, double? DistanceMeters, double? HeightDifference);

/// <summary>Turns the player's pose and a step's location into an arrow, a distance and "higher/lower".</summary>
public static class Compass
{
    /// <summary>Height differences smaller than this are not worth mentioning.</summary>
    public const double HeightThreshold = 3;

    public static CompassReading Read(PlayerPose player, StepLocation target)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(target);
        if (!target.HasPoint || target.MapId != player.MapId)
        {
            return new CompassReading(target.MapId == player.MapId, null, null, null);
        }

        var dx = target.X!.Value - player.X;
        var dy = target.Y!.Value - player.Y;
        var distance = Math.Sqrt((dx * dx) + (dy * dy)) * WorldMap.MetersPerUnit;

        double? angle = null;
        var headingLength = Math.Sqrt((player.HeadingX * player.HeadingX) + (player.HeadingY * player.HeadingY));
        if (headingLength > 1e-3 && distance > 1e-6)
        {
            // In a y-down plane a positive cross product turns clockwise, which is to the right on screen.
            var cross = (player.HeadingX * dy) - (player.HeadingY * dx);
            var dot = (player.HeadingX * dx) + (player.HeadingY * dy);
            angle = Math.Atan2(cross, dot) * 180 / Math.PI;
        }

        double? height = target.Height is { } h ? h - player.Height : null;
        return new CompassReading(true, angle, distance, height);
    }

    /// <summary>"voor je", "rechtsvoor", "rechts", "rechtsachter", "achter je", and the same to the left.</summary>
    public static string DirectionText(double angleDegrees)
    {
        var a = Math.Abs(angleDegrees);
        var side = angleDegrees >= 0 ? "rechts" : "links";
        return a switch
        {
            < 22.5 => "voor je",
            < 67.5 => side + "voor",
            < 112.5 => side,
            < 157.5 => side + "achter",
            _ => "achter je",
        };
    }

    public static string DistanceText(double meters, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        return meters < 1000
            ? string.Create(culture, $"{Math.Round(meters):0} m")
            : string.Create(culture, $"{meters / 1000:0.0} km");
    }

    /// <summary>"12 m hoger", "5 m lager", or <c>null</c> when the difference is small or unknown.</summary>
    public static string? HeightText(double? difference, CultureInfo? culture = null)
    {
        if (difference is not { } d || Math.Abs(d) < HeightThreshold)
        {
            return null;
        }

        culture ??= CultureInfo.CurrentCulture;
        return string.Create(culture, $"{Math.Round(Math.Abs(d)):0} m {(d > 0 ? "hoger" : "lager")}");
    }
}
