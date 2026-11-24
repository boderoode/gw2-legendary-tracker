namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>An achievement category of <c>/v2/achievements/categories</c>, e.g. "Legendary Weapons".</summary>
public sealed record AchievementCategory(int Id, string Name, IReadOnlyList<int> AchievementIds)
{
    public bool Equals(AchievementCategory? other) =>
        other is not null && Id == other.Id && Name == other.Name && AchievementIds.SequenceEqual(other.AchievementIds);

    public override int GetHashCode() => HashCode.Combine(Id, Name);
}

/// <summary>The account's progress on one achievement: whether it is done, and which bits (steps) are.</summary>
public sealed record AccountAchievementBits(int Id, bool Done, IReadOnlyList<int> Bits)
{
    public bool Equals(AccountAchievementBits? other) =>
        other is not null && Id == other.Id && Done == other.Done && Bits.SequenceEqual(other.Bits);

    public override int GetHashCode() => HashCode.Combine(Id, Done, Bits.Count);
}

/// <summary>
/// Reads pages of the Guild Wars 2 Wiki through its MediaWiki API, politely: one request at a time with a pause in
/// between, and with a User-Agent that names the app. Implementations throw <see cref="Gw2.Gw2ApiException"/>.
/// </summary>
public interface IWikiClient
{
    /// <summary>The page's wikitext, or <c>null</c> when the page does not exist.</summary>
    Task<string?> GetWikitextAsync(string title, CancellationToken cancellationToken = default);
}
