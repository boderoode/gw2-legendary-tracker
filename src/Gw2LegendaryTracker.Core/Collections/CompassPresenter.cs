using System.Globalization;

namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>What the overlay's compass shows for the next step.</summary>
/// <param name="Angle">Rotation of the arrow, clockwise from straight up; <c>null</c> without an arrow.</param>
/// <param name="Headline">The big line: the distance ("85 m"), or what to do when there is no arrow.</param>
/// <param name="Detail">The small line: direction and height ("rechtsvoor · 12 m hoger"), or an explanation.</param>
public sealed record CompassView(double? Angle, string Headline, string? Detail)
{
    public bool HasArrow => Angle is not null;
}

/// <summary>Turns the game link and the next step into the compass texts of the overlay.</summary>
public static class CompassPresenter
{
    /// <summary>Closer than this the step is "here".</summary>
    public const double ArrivedMeters = 8;

    public static CompassView Describe(GameLink link, StepLocation? target, CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(link);
        culture ??= CultureInfo.CurrentCulture;

        if (target is null)
        {
            return new CompassView(null, "Geen stap met een plek", "Alle open stappen zijn zonder plek of klaar.");
        }

        if (!target.HasPoint)
        {
            return target.MapName is { } zone
                ? new CompassView(null, $"Ergens in {zone}", "De wiki weet alleen de zone. Gebruik \"markeer hier\" als je de plek vindt.")
                : new CompassView(null, "Geen plek op de kaart", target.Label);
        }

        switch (link.State)
        {
            case GameLinkState.NotRunning:
                return new CompassView(null, $"Ga naar {target.MapName}", "Start Guild Wars 2 en ga een map in voor het kompas.");
            case GameLinkState.Stale:
                return new CompassView(null, $"Ga naar {target.MapName}", "Het spel geeft nu geen positie door (laadscherm of karakterkeuze).");
        }

        var position = link.Position!;
        var reading = Compass.Read(position.ToPose(), target);
        if (!reading.OnSameMap)
        {
            return new CompassView(null, $"Ga naar {target.MapName}", target.Waypoint is null ? null : "Kopieer de waypoint en plak hem in de chat.");
        }

        var distance = reading.DistanceMeters!.Value;
        var height = Compass.HeightText(reading.HeightDifference, culture);
        if (distance < ArrivedMeters)
        {
            return new CompassView(null, "Je bent er", height ?? target.Label);
        }

        var direction = reading.AngleDegrees is { } angle ? Compass.DirectionText(angle) : null;
        var detail = string.Join(" · ", new[] { direction, height }.OfType<string>());
        return new CompassView(reading.AngleDegrees, Compass.DistanceText(distance, culture), detail.Length == 0 ? null : detail);
    }
}
