using System.Text.Json;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.Infrastructure.Combat;

public sealed record PreviousAttempt(ArchiveEntry Entry, FightReport Report, int Player, int Phase)
{
    public Breakdown? Recent { get; init; }
}

public sealed partial class CombatArchive
{
    public PreviousAttempt? FindPrevious(ArchiveEntry entry, FightReport current, int player, int phase,
        CancellationToken token = default)
    {
        if (entry.Started is not { } start || current.IsBridge || current.IsSummary ||
            string.IsNullOrWhiteSpace(current.CharacterName(player)) || string.IsNullOrWhiteSpace(current.Phases[phase]) ||
            UniqueMatch(current.Phases, current.Phases[phase]) < 0 ||
            UniqueMatch(current.Players, current.Players[player]) < 0) return null;

        PreviousAttempt? nearest = null;
        var samples = new List<PullSample>();
        var seen = new HashSet<DateTimeOffset>();
        foreach (var candidate in ListReports())
        {
            token.ThrowIfCancellationRequested();
            if (candidate.Name != current.Name || candidate.Started is not { } time || time >= start ||
                candidate.Outcome == "Saved") continue;
            try
            {
                var previous = Load(candidate.Id);
                if (previous.Name != current.Name || previous.IsBridge || previous.IsSummary ||
                    current.IsEvtc != previous.IsEvtc || current.ChallengeMode != previous.ChallengeMode ||
                    current.LegendaryChallenge != previous.LegendaryChallenge ||
                    current.EncounterId != previous.EncounterId) continue;

                var actor = UniqueMatch(previous.Players, current.Players[player]);
                var segment = UniqueMatch(previous.Phases, current.Phases[phase]);
                if (actor < 0 || segment < 0 || previous.Measurements(actor, segment, 0).Dps == null) continue;
                nearest ??= new(candidate, previous, actor, segment);
                if (current.GameBuild != previous.GameBuild || !seen.Add(time)) continue;
                samples.Add(PullSample.From(previous, actor, segment));
                if (samples.Count == 5) break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                // Continue past an unreadable or concurrently removed attempt.
            }
        }
        if (nearest == null || samples.Count < 2 || current.Measurements(player, phase, 0).Dps == null) return nearest;
        return nearest with { Recent = PullSample.Compare(PullSample.From(current, player, phase), samples) };
    }

    private static int UniqueMatch(IReadOnlyList<string> values, string value)
    {
        var index = -1;
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] != value) continue;
            if (index >= 0) return -1;
            index = i;
        }
        return index;
    }
}
