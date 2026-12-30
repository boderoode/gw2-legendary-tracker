using System.Data.Common;
using Gw2LegendaryTracker.Core.Gw2;

namespace Gw2LegendaryTracker.Core.Collections;

public enum CollectionSyncState
{
    Never,
    Succeeded,
    NoPermission,
    Failed,
}

public sealed record CollectionSyncStatus(CollectionSyncState State, string? Error = null)
{
    public static CollectionSyncStatus Initial { get; } = new(CollectionSyncState.Never);
}

/// <summary>
/// Fetches which collection steps the account has done, as part of a sync. Like the masteries it never fails the sync:
/// a missing "progression" permission or a failed fetch only changes <see cref="Status"/>.
/// </summary>
public sealed class CollectionProgressService : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IGw2ApiClient _api;
    private readonly ICollectionStore _store;
    private readonly CollectionCatalog _catalog;
    private readonly TimeProvider _time;
    private AccountCollectionProgress? _progress;
    private CollectionSyncStatus _status = CollectionSyncStatus.Initial;

    public CollectionProgressService(IGw2ApiClient api, ICollectionStore store, CollectionCatalog catalog, TimeProvider? time = null)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Raised after <see cref="Progress"/> or <see cref="Status"/> changed; may be raised on any thread.</summary>
    public event EventHandler? Changed;

    /// <summary>The done steps from the last successful sync; <c>null</c> without them or without the "progression" permission.</summary>
    public AccountCollectionProgress? Progress => Status.State == CollectionSyncState.NoPermission ? null : Volatile.Read(ref _progress);

    public CollectionSyncStatus Status => Volatile.Read(ref _status);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var progress = await _store.LoadProgressAsync(cancellationToken).ConfigureAwait(false);
        Volatile.Write(ref _progress, progress);
        if (progress is not null)
        {
            Volatile.Write(ref _status, new CollectionSyncStatus(CollectionSyncState.Succeeded));
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task RefreshAsync(string apiKey, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await RefreshCoreAsync(apiKey, permissions, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task RefreshCoreAsync(string apiKey, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken)
    {
        try
        {
            await _catalog.RefreshIfStaleAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is Gw2ApiException or IOException or InvalidOperationException or DbException)
        {
            // Public data; the stored copy stays in use and the next sync tries again.
        }

        if (!ApiPermissions.Has(permissions, ApiPermissions.Progression))
        {
            Report(new CollectionSyncStatus(CollectionSyncState.NoPermission));
            return;
        }

        var ids = _catalog.Collections.Select(c => c.Definition.AchievementId).ToList();
        if (ids.Count == 0)
        {
            // The collections themselves are not known yet (offline at first start): storing "nothing done" would wipe
            // out what is known. The next sync tries again.
            return;
        }

        AccountCollectionProgress progress;
        try
        {
            ids.AddRange(ReturnJourney.Groups.SelectMany(g => g.Parts).Select(p => p.AchievementId));
            var bits = await _api.GetAccountAchievementBitsAsync(apiKey, ids, cancellationToken).ConfigureAwait(false);
            progress = new AccountCollectionProgress(_time.GetUtcNow(), bits);
        }
        catch (Gw2ApiException ex)
        {
            Report(new CollectionSyncStatus(ex.Kind == Gw2ApiErrorKind.MissingPermissions ? CollectionSyncState.NoPermission : CollectionSyncState.Failed, ex.Message));
            return;
        }

        try
        {
            await _store.SaveProgressAsync(progress, cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _progress, progress);
            Report(new CollectionSyncStatus(CollectionSyncState.Succeeded));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DbException)
        {
            Report(new CollectionSyncStatus(CollectionSyncState.Failed, "Opslaan van de collectievoortgang is mislukt."));
        }
    }

    private void Report(CollectionSyncStatus status)
    {
        Volatile.Write(ref _status, status);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
