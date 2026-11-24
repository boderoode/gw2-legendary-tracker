namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>A collection achievement with the category it was found in and its place in that category.</summary>
public sealed record CollectionListing(CollectionDefinition Definition, string Category, int Order);

public sealed record StoredCollections(IReadOnlyList<CollectionListing> Collections, DateTimeOffset? FetchedUtc);

public sealed record StoredWorld(WorldMap World, DateTimeOffset FetchedUtc);

/// <summary>A wiki page as fetched; <see cref="Wikitext"/> is <c>null</c> when the page did not exist.</summary>
public sealed record CachedWikiPage(string? Wikitext, DateTimeOffset FetchedUtc);

/// <summary>The account's done bits of the collections, from the last collection sync.</summary>
public sealed record AccountCollectionProgress(DateTimeOffset CapturedUtc, IReadOnlyList<AccountAchievementBits> Achievements)
{
    public static AccountCollectionProgress Empty { get; } = new(DateTimeOffset.MinValue, []);

    public AccountAchievementBits? Of(int achievementId) => Achievements.FirstOrDefault(a => a.Id == achievementId);
}

/// <summary>Public collection data, the steps' locations as found, and the account's progress.</summary>
public interface ICollectionStore
{
    Task<StoredCollections> LoadCollectionsAsync(CancellationToken cancellationToken = default);

    Task SaveCollectionsAsync(IReadOnlyCollection<CollectionListing> collections, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default);

    Task<StoredWorld?> LoadWorldAsync(CancellationToken cancellationToken = default);

    Task SaveWorldAsync(WorldMap world, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default);

    Task<CachedWikiPage?> GetWikiPageAsync(string title, CancellationToken cancellationToken = default);

    Task SaveWikiPageAsync(string title, string? wikitext, DateTimeOffset fetchedUtc, CancellationToken cancellationToken = default);

    /// <summary>The steps of a collection with what the wiki said about their place; empty when not located yet.</summary>
    Task<IReadOnlyList<CollectionStep>> LoadStepsAsync(int achievementId, CancellationToken cancellationToken = default);

    Task<DateTimeOffset?> GetLocatedUtcAsync(int achievementId, CancellationToken cancellationToken = default);

    Task ReplaceStepsAsync(int achievementId, IReadOnlyCollection<CollectionStep> steps, DateTimeOffset locatedUtc, CancellationToken cancellationToken = default);

    Task<AccountCollectionProgress?> LoadProgressAsync(CancellationToken cancellationToken = default);

    Task SaveProgressAsync(AccountCollectionProgress progress, CancellationToken cancellationToken = default);
}

/// <summary>The player's own marks (user data, exported) and the markers of imported packs.</summary>
public interface IMarkStore
{
    Task<IReadOnlyList<OwnMark>> LoadOwnMarksAsync(CancellationToken cancellationToken = default);

    Task SetOwnMarkAsync(OwnMark mark, CancellationToken cancellationToken = default);

    Task RemoveOwnMarkAsync(int achievementId, int bit, CancellationToken cancellationToken = default);

    /// <summary>Replaces all own marks, for an import of the user data.</summary>
    Task ReplaceOwnMarksAsync(IReadOnlyCollection<OwnMark> marks, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PackMarker>> LoadPackMarkersAsync(CancellationToken cancellationToken = default);

    /// <summary>Replaces the markers of one pack (importing a pack again updates it).</summary>
    Task ReplacePackAsync(string pack, IReadOnlyCollection<PackMarker> markers, CancellationToken cancellationToken = default);

    Task RemovePackAsync(string pack, CancellationToken cancellationToken = default);
}
