namespace Gw2LegendaryTracker.Core.Collections;

/// <summary>The player's own marks and the markers of imported packs, kept in memory for the screen and stored on change.</summary>
public sealed class MarkService : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IMarkStore _store;
    private IReadOnlyDictionary<string, OwnMark> _own = new Dictionary<string, OwnMark>();
    private IReadOnlyList<PackMarker> _packs = [];

    public MarkService(IMarkStore store) => _store = store ?? throw new ArgumentNullException(nameof(store));

    /// <summary>Raised after marks or pack markers changed; may be raised on any thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Own marks by step key.</summary>
    public IReadOnlyDictionary<string, OwnMark> OwnMarks => Volatile.Read(ref _own);

    public IReadOnlyList<PackMarker> PackMarkers => Volatile.Read(ref _packs);

    /// <summary>The imported packs with how many achievement markers each has.</summary>
    public IReadOnlyList<(string Pack, int Markers)> Packs =>
        [.. PackMarkers.GroupBy(m => m.Pack, StringComparer.Ordinal).Select(g => (g.Key, g.Count())).OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The first marker any pack has for a step, by step key.</summary>
    public IReadOnlyDictionary<string, PackMarker> PackMarkerByStep =>
        PackMarkers.GroupBy(m => m.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var own = await _store.LoadOwnMarksAsync(cancellationToken).ConfigureAwait(false);
        var packs = await _store.LoadPackMarkersAsync(cancellationToken).ConfigureAwait(false);
        Publish(own, packs);
    }

    public Task SetOwnMarkAsync(OwnMark mark, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mark);
        return WriteAsync(() => _store.SetOwnMarkAsync(mark, cancellationToken), cancellationToken);
    }

    public Task RemoveOwnMarkAsync(int achievementId, int bit, CancellationToken cancellationToken = default) =>
        WriteAsync(() => _store.RemoveOwnMarkAsync(achievementId, bit, cancellationToken), cancellationToken);

    public Task ReplaceOwnMarksAsync(IReadOnlyCollection<OwnMark> marks, CancellationToken cancellationToken = default) =>
        WriteAsync(() => _store.ReplaceOwnMarksAsync(marks, cancellationToken), cancellationToken);

    public Task ReplacePackAsync(string pack, IReadOnlyCollection<PackMarker> markers, CancellationToken cancellationToken = default) =>
        WriteAsync(() => _store.ReplacePackAsync(pack, markers, cancellationToken), cancellationToken);

    public Task RemovePackAsync(string pack, CancellationToken cancellationToken = default) =>
        WriteAsync(() => _store.RemovePackAsync(pack, cancellationToken), cancellationToken);

    public void Dispose() => _gate.Dispose();

    /// <summary>One write at a time; afterwards the stored state is read back, so memory never differs from the database.</summary>
    private async Task WriteAsync(Func<Task> write, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await write().ConfigureAwait(false);
            var own = await _store.LoadOwnMarksAsync(cancellationToken).ConfigureAwait(false);
            var packs = await _store.LoadPackMarkersAsync(cancellationToken).ConfigureAwait(false);
            Publish(own, packs);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Publish(IReadOnlyList<OwnMark> own, IReadOnlyList<PackMarker> packs)
    {
        Volatile.Write(ref _own, own.GroupBy(m => m.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal));
        Volatile.Write(ref _packs, packs);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
