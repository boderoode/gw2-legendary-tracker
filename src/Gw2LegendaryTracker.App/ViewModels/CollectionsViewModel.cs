using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Gw2;
using Gw2LegendaryTracker.Core.Logging;
using Gw2LegendaryTracker.Core.State;
using Gw2LegendaryTracker.Infrastructure.Markers;

namespace Gw2LegendaryTracker.App.ViewModels;

/// <summary>A collection journey in the list, e.g. "Astralaria" with its four parts.</summary>
public sealed record CollectionGroupRow(CollectionGroup Group)
{
    public string Name => Group.Name;

    public string Detail => string.Create(CultureInfo.CurrentCulture, $"{Group.Category} · {Group.Parts.Count} {(Group.Parts.Count == 1 ? "part" : "parts")} · {Group.StepCount} steps");

    public override string ToString() => Name;
}

/// <summary>One step as the tab and the overlay show it.</summary>
public sealed record CollectionStepRow(CollectionStepView View, bool HasOwnMark)
{
    public string Key => View.Key;

    public string Name => View.Step.Name;

    public StepState State => View.State;

    public string StateText => View.State switch
    {
        StepState.Done => "Done",
        StepState.Locked => "Locked",
        _ => "Open",
    };

    public string WhereText => CollectionPresenter.WhereText(View.Location);

    public string SourceText => CollectionPresenter.SourceText(View.Location.Source);

    /// <summary>"Where" with how sure it is; an own mark or a pack marker already says where it comes from.</summary>
    public string WhereWithSource => View.Location.Source is LocationSource.OwnMark or LocationSource.MarkerPack
        ? WhereText
        : $"{WhereText} · {SourceText}";

    public string? Hint => View.Step.Hint;

    public bool HasHint => !string.IsNullOrEmpty(View.Step.Hint);

    public string? Waypoint => View.Location.Waypoint;

    public bool HasWaypoint => View.Location.Waypoint is not null && View.State == StepState.Open;

    public string? WaypointToolTip => Waypoint is null ? null : $"Copy waypoint {Waypoint}";

    public string WaypointButtonName => $"Copy waypoint for {Name}";

    /// <summary>The wiki page of the step's item; the name is the item's English name, as the wiki titles its pages.</summary>
    public string WikiUrl => "https://wiki.guildwars2.com/wiki/" + Uri.EscapeDataString(Name.Replace(' ', '_'));

    public string WikiButtonName => $"Open wiki for {Name}";

    public string AccessibleName => $"{Name}, {StateText}, {WhereText}";
}

public sealed record CollectionPartRow(CollectionPartView View, IReadOnlyList<CollectionStepRow> Steps)
{
    public string Title => View.Definition.Name;

    public string ProgressText => View.IsLocked ? "Complete the previous part first" : View.ProgressText;
}

/// <summary>A stop of the route; a new map starts a new section.</summary>
public sealed record RouteStopRow(int Number, CollectionStepRow Step, string? TeleportText, string? MapHeader)
{
    public bool HasTeleport => TeleportText is not null;

    public bool HasMapHeader => MapHeader is not null;
    public string? Directions { get; init; }
}

public sealed record MarkerPackRow(string Name, string CountText);

/// <summary>
/// The Collections tab and the overlay's Collection mode: a collection journey with its steps, where they are, a route,
/// and a compass from the game's position. The position is only read while the overlay shows this mode.
/// </summary>
public sealed class CollectionsViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan TrackInterval = TimeSpan.FromMilliseconds(100);

    private readonly CollectionCatalog _catalog;
    private readonly CollectionProgressService _progress;
    private readonly MarkService _marks;
    private readonly IGameLink _game;
    private readonly AppState _state;
    private readonly IAppLog _log;
    private readonly Dispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly DispatcherTimer _noticeTimer;
    private readonly DispatcherTimer _trackTimer;
    private readonly Dictionary<int, IReadOnlyList<CollectionStep>> _steps = [];

    private IReadOnlyList<CollectionGroupRow> _allGroups = [];
    private IReadOnlyList<CollectionGroupRow> _groups = [];
    private CollectionGroupRow? _selected;
    private string _search = string.Empty;
    private CollectionView? _view;
    private IReadOnlyList<CollectionPartRow> _parts = [];
    private IReadOnlyList<RouteStopRow> _route = [];
    private IReadOnlyList<CollectionStepRow> _elsewhere = [];
    private IReadOnlyList<RouteStopRow> _overlayRoute = [];
    private IReadOnlyList<MarkerPackRow> _packs = [];
    private CollectionStepRow? _next;
    private CompassView _compass = new(null, string.Empty, null);
    private GameLink _link = GameLink.NotRunning;
    private int? _routeMapId;
    private CancellationTokenSource? _locating;
    private string? _locateText;
    private string? _message;
    private bool _isError;
    private string? _overlayNotice;
    private bool _isTracking;

    public CollectionsViewModel(
        CollectionCatalog catalog,
        CollectionProgressService progress,
        MarkService marks,
        IGameLink game,
        AppState state,
        IAppLog log,
        Dispatcher dispatcher,
        TimeProvider? time = null)
    {
        _catalog = catalog;
        _progress = progress;
        _marks = marks;
        _game = game;
        _state = state;
        _log = log;
        _dispatcher = dispatcher;
        _time = time ?? TimeProvider.System;
        _noticeTimer = new DispatcherTimer(NoticeDuration, DispatcherPriority.Background, (_, _) => ClearOverlayNotice(), dispatcher) { IsEnabled = false };
        _trackTimer = new DispatcherTimer(TrackInterval, DispatcherPriority.Background, (_, _) => Track(), dispatcher) { IsEnabled = false };

        _catalog.Changed += OnCatalogChanged;
        _progress.Changed += OnDataChanged;
        _marks.Changed += OnDataChanged;

        LocateCommand = new RelayCommand(() => _ = LocateAsync(force: false));
        RefreshLocationsCommand = new RelayCommand(() => _ = LocateAsync(force: true));
        CancelLocateCommand = new RelayCommand(() => _locating?.Cancel());
        CopyWaypointCommand = new RelayCommand<string>(waypoint => Copy(waypoint, inOverlay: false));
        OverlayCopyWaypointCommand = new RelayCommand<string>(waypoint => Copy(waypoint, inOverlay: true));
        OpenWikiCommand = new RelayCommand<string>(Services.LinkOpener.Open);
        RemoveMarkCommand = new RelayCommand<CollectionStepRow>(row => _ = RemoveMarkAsync(row, inOverlay: false));
        MarkStepHereCommand = new RelayCommand<CollectionStepRow>(row => _ = MarkHereAsync(row));
        ClearNextMarkCommand = new RelayCommand(() => _ = RemoveMarkAsync(Next, inOverlay: true));
        RemovePackCommand = new RelayCommand<MarkerPackRow>(pack => _ = RemovePackAsync(pack));
        RefreshProgressCommand = new RelayCommand(() => SyncRequested?.Invoke(this, EventArgs.Empty));
        DismissMessageCommand = new RelayCommand(() => Message = null);
    }

    /// <summary>The view puts the text on the clipboard (only the view may touch it).</summary>
    public event EventHandler<ClipboardRequest>? ClipboardRequested;

    /// <summary>The done steps should be fetched again (after locating, or on request).</summary>
    public event EventHandler? SyncRequested;

    public ICommand LocateCommand { get; }

    public ICommand RefreshLocationsCommand { get; }

    public ICommand CancelLocateCommand { get; }

    public ICommand CopyWaypointCommand { get; }

    public ICommand OverlayCopyWaypointCommand { get; }

    public ICommand OpenWikiCommand { get; }

    public ICommand RemoveMarkCommand { get; }

    public ICommand MarkStepHereCommand { get; }

    /// <summary>The overlay's undo for a mark set by mistake on the next step.</summary>
    public ICommand ClearNextMarkCommand { get; }

    public ICommand RemovePackCommand { get; }

    public ICommand RefreshProgressCommand { get; }

    public ICommand DismissMessageCommand { get; }

    public IReadOnlyList<CollectionGroupRow> Groups
    {
        get => _groups;
        private set => Set(ref _groups, value, nameof(Groups), nameof(HasNoGroups), nameof(NoSearchResults));
    }

    public bool HasNoGroups => _allGroups.Count == 0;

    public bool NoSearchResults => !HasNoGroups && Groups.Count == 0;

    public string Search
    {
        get => _search;
        set
        {
            if (_search != value)
            {
                _search = value ?? string.Empty;
                RaisePropertyChanged(nameof(Search));
                ApplySearch();
            }
        }
    }

    public CollectionGroupRow? SelectedGroup
    {
        get => _selected;
        set
        {
            if (Equals(_selected?.Group, value?.Group))
            {
                return;
            }

            _locating?.Cancel();
            _selected = value;
            _guideKey = null;
            _priority = null;
            RaisePropertyChanged(nameof(SelectedGroup));
            RaisePropertyChanged(nameof(HasSelection));
            RaisePropertyChanged(nameof(HasNoSelection));
            if (value is not null)
            {
                _ = PersistSelectionAsync(value.Name);
            }

            _ = LoadStepsAsync();
        }
    }

    public bool HasSelection => _selected is not null;

    public bool HasNoSelection => !HasSelection;

    public string Title => _selected?.Name ?? string.Empty;

    public double Progress => _view?.Progress ?? 0;

    public string ProgressText => _view switch
    {
        null => string.Empty,
        { KnowsProgress: false } view => string.Create(CultureInfo.CurrentCulture, $"Progress unknown · {view.TotalCount} steps"),
        var view => view.ProgressText,
    };

    public IReadOnlyList<CollectionPartRow> Parts
    {
        get => _parts;
        private set => Set(ref _parts, value, nameof(Parts));
    }

    public IReadOnlyList<RouteStopRow> Route
    {
        get => _route;
        private set => Set(ref _route, value, nameof(Route), nameof(HasRoute));
    }

    public bool HasRoute => _route.Count > 0;
    public bool ShowWorldPath { get; set; }
    public IReadOnlyList<System.Numerics.Vector3>? ActiveTrail { get; private set; }
    public bool UsesWiki => _selected?.Group.Independent != true;

    public IReadOnlyList<CollectionStepRow> Elsewhere
    {
        get => _elsewhere;
        private set => Set(ref _elsewhere, value, nameof(Elsewhere), nameof(HasElsewhere));
    }

    public bool HasElsewhere => _elsewhere.Count > 0;

    /// <summary>Some parts of the selected collection have no places yet.</summary>
    public bool NeedsLocating => UsesWiki && _selected is not null && _selected.Group.Parts.Any(p => !_steps.ContainsKey(p.AchievementId)) && !IsLocating;

    public bool IsLocating => _locating is not null;

    public bool CanRefreshLocations => _selected is not null && !NeedsLocating && !IsLocating;

    public string? LocateText
    {
        get => _locateText;
        private set => Set(ref _locateText, value, nameof(LocateText));
    }

    /// <summary>The account's progress is unknown: the key lacks "progression", or no sync has run yet.</summary>
    public bool ProgressUnknown => _view is { KnowsProgress: false };

    public string ProgressUnknownText => _progress.Status.State == CollectionSyncState.NoPermission
        ? "Add progression access to sync completed steps. Until then all steps appear open."
        : "Sync your account to hide completed steps.";

    public IReadOnlyList<MarkerPackRow> Packs
    {
        get => _packs;
        private set => Set(ref _packs, value, nameof(Packs), nameof(HasPacks));
    }

    public bool HasPacks => _packs.Count > 0;

    public string? Message
    {
        get => _message;
        private set => Set(ref _message, value, nameof(Message), nameof(HasMessage));
    }

    public bool HasMessage => _message is not null;

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value, nameof(IsError));
    }

    // ---- Overlay ----

    public CollectionStepRow? Next
    {
        get => _next;
        private set => Set(ref _next, value, nameof(Next), nameof(HasNext));
    }

    public bool HasNext => _next is not null;

    private string? _guideKey;
    private string? _priority;
    private bool _allowWaypointAdvance;

    public void StartAt(RouteStopRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _priority = row.Step.Key;
        _guideKey = null;
        Rebuild();
    }
    private int _guideIndex;
    private IReadOnlyList<CollectionStep> _guide = [];
    public bool HasGuide => _guide.Count > 1;
    public string GuideLabel => $"Stop {_guideIndex + 1} / {_guide.Count}";
    public bool CanGoBack => _guideIndex > 0;
    public bool CanGoForward => _guideIndex + 1 < _guide.Count;

    public void MoveGuide(int change)
    {
        if (Next is not { } current || !HasGuide) return;
        if (change != 0) _allowWaypointAdvance = false;
        _guideIndex = Math.Clamp(_guideIndex + change, 0, _guide.Count - 1);
        var step = _guide[_guideIndex];
        Next = current with { View = current.View with { Step = step, Location = step.Location } };
        UpdateCompass();
        RaisePropertyChanged(nameof(GuideLabel));
        RaisePropertyChanged(nameof(CanGoBack));
        RaisePropertyChanged(nameof(CanGoForward));
    }

    public double CompassAngle => _compass.Angle ?? 0;

    public bool HasArrow => _compass.HasArrow;

    public string CompassHeadline => _compass.Headline;

    public string? CompassDetail => _compass.Detail;

    public bool HasCompassDetail => !string.IsNullOrEmpty(_compass.Detail);

    /// <summary>Expanded overlay: the next stops on the map of the next step.</summary>
    public IReadOnlyList<RouteStopRow> OverlayRoute
    {
        get => _overlayRoute;
        private set => Set(ref _overlayRoute, value, nameof(OverlayRoute));
    }

    public string? OverlayNotice
    {
        get => _overlayNotice;
        private set => Set(ref _overlayNotice, value, nameof(OverlayNotice), nameof(HasOverlayNotice));
    }

    public bool HasOverlayNotice => _overlayNotice is not null;

    /// <summary>Set while the overlay shows this mode: only then the game's position is read, ten times a second.</summary>
    public bool IsTracking
    {
        get => _isTracking;
        set
        {
            if (_isTracking == value)
            {
                return;
            }

            _isTracking = value;
            if (value)
            {
                Track();
                _trackTimer.Start();
            }
            else
            {
                _trackTimer.Stop();
            }
        }
    }

    public async Task InitializeAsync()
    {
        try
        {
            await _catalog.LoadAsync();
            await _progress.LoadAsync();
            await _marks.LoadAsync();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DbException)
        {
            Report(true, $"De collecties konden niet worden geladen: {ex.Message}");
            _log.Failure("Collecties laden mislukt", ex);
        }

        _ = RefreshCatalogAsync();
    }

    /// <summary>Saves where the player stands as the place of the overlay's next step ("markeer hier" hotkey).</summary>
    public Task MarkNextHereAsync() => MarkHereAsync(Next);

    public void ShowOverlayNotice(string text)
    {
        OverlayNotice = text;
        _noticeTimer.Stop();
        _noticeTimer.Start();
    }

    public void ClearOverlayNotice()
    {
        _noticeTimer.Stop();
        OverlayNotice = null;
    }

    /// <summary>Reads a marker pack (a .taco file) and keeps its achievement markers. The pack file itself is not stored.</summary>
    public async Task ImportPackAsync(string path)
    {
        try
        {
            var result = await Task.Run(() => TacoPackReader.Read(path));
            await _marks.ReplacePackAsync(result.Pack, result.Markers);
            var collections = _allGroups.SelectMany(g => g.Group.Parts).Select(p => p.AchievementId).ToHashSet();
            var forCollections = result.Markers.Where(m => collections.Contains(m.AchievementId)).Select(m => m.Key).Distinct().Count();
            var skipped = result.SkippedFiles > 0 ? string.Create(CultureInfo.CurrentCulture, $" {result.SkippedFiles} bestand(en) in het pack waren onleesbaar en zijn overgeslagen.") : string.Empty;
            Report(false, string.Create(
                CultureInfo.CurrentCulture,
                $"Marker pack \"{result.Pack}\" ingelezen: {result.Markers.Count} markers bij achievements, waarvan {forCollections} stap(pen) van Legendary-collecties.{skipped}"));
            _log.Info($"Marker pack ingelezen ({result.Markers.Count} markers, {forCollections} collectiestappen)");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or DbException or InvalidOperationException)
        {
            Report(true, $"Het marker pack kon niet worden ingelezen: {ex.Message}");
            _log.Failure("Marker pack inlezen mislukt", ex);
        }
    }

    public void Report(bool isError, string message)
    {
        IsError = isError;
        Message = message;
    }

    public void Dispose()
    {
        _trackTimer.Stop();
        _noticeTimer.Stop();
        _locating?.Cancel();
        _locating?.Dispose();
        _catalog.Changed -= OnCatalogChanged;
        _progress.Changed -= OnDataChanged;
        _marks.Changed -= OnDataChanged;
    }

    private void OnCatalogChanged(object? sender, EventArgs e) => _dispatcher.InvokeAsync(() =>
    {
        _allGroups = [.. ReturnJourney.Selection.Concat(CollectionGroups.Group(_catalog.Collections)).Select(g => new CollectionGroupRow(g))];
        RaisePropertyChanged(nameof(HasNoGroups));
        ApplySearch();
        if (_selected is null && _state.Settings.SelectedCollection is { } stored)
        {
            SelectedGroup = _allGroups.FirstOrDefault(g => string.Equals(g.Name, stored, StringComparison.Ordinal));
        }
        else if (_selected is not null)
        {
            // A refreshed catalog gives new objects; keep the same journey selected.
            _selected = _allGroups.FirstOrDefault(g => g.Name == _selected.Name && g.Group.Category == _selected.Group.Category) ?? _selected;
            RaisePropertyChanged(nameof(SelectedGroup));
            Rebuild();
        }
    });

    private void OnDataChanged(object? sender, EventArgs e) => _dispatcher.InvokeAsync(Rebuild);

    private void ApplySearch()
    {
        var term = _search.Trim();
        Groups = term.Length == 0
            ? _allGroups
            : [.. _allGroups.Where(g => g.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || g.Group.Category.Contains(term, StringComparison.OrdinalIgnoreCase)
                || g.Group.Parts.Any(p => p.Name.Contains(term, StringComparison.OrdinalIgnoreCase)))];
    }

    private async Task RefreshCatalogAsync()
    {
        try
        {
            await _catalog.RefreshIfStaleAsync();
        }
        catch (Exception ex) when (ex is Gw2ApiException or IOException or InvalidOperationException or DbException)
        {
            // Offline: the stored collections and maps stay in use.
            _log.Warning($"Collecties ophalen mislukt: {ex.Message}");
            return;
        }

        // At the very first start the sync runs before the collections are known and skips them; ask again now.
        if (_progress.Status.State == CollectionSyncState.Never && _catalog.Collections.Count > 0)
        {
            SyncRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task PersistSelectionAsync(string name)
    {
        try
        {
            await _state.UpdateAsync(s => s with { SelectedCollection = name });
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DbException)
        {
            _log.Warning($"Gekozen collectie opslaan mislukt: {ex.Message}");
        }
    }

    private async Task LoadStepsAsync()
    {
        _steps.Clear();
        if (!UsesWiki)
        {
            Rebuild();
            return;
        }
        if (_selected is { } selected)
        {
            try
            {
                foreach (var part in selected.Group.Parts)
                {
                    var steps = await _catalog.StepsAsync(part.AchievementId);
                    if (steps.Count == part.Bits.Count)
                    {
                        _steps[part.AchievementId] = steps;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or DbException)
            {
                Report(true, $"Could not load steps: {ex.Message}");
            }
        }

        _routeMapId = null;
        Rebuild();
    }

    private async Task LocateAsync(bool force)
    {
        if (_selected is not { } selected || IsLocating || !UsesWiki)
        {
            return;
        }

        using var cancel = new CancellationTokenSource();
        _locating = cancel;
        RaiseLocating();
        var total = selected.Group.StepCount;
        var done = 0;
        try
        {
            foreach (var part in selected.Group.Parts)
            {
                var offset = done;
                var progress = new Progress<int>(n => LocateText = string.Create(CultureInfo.CurrentCulture, $"Looking up locations… {offset + n} of {total}"));
                _steps[part.AchievementId] = await _catalog.LocateAsync(part.AchievementId, force, progress, cancel.Token);
                done += part.Bits.Count;
                Rebuild();
            }

            Report(false, "Locations saved locally. Check each step for accuracy.");
            _log.Info($"Collectie {selected.Name} opgezocht ({total} stappen)");
        }
        catch (OperationCanceledException)
        {
            Report(false, "Search stopped. You can resume later.");
        }
        catch (Exception ex) when (ex is Gw2ApiException or IOException or InvalidOperationException or DbException)
        {
            Report(true, $"Search interrupted: {ex.Message} Existing results were saved.");
            _log.Warning($"Collectie opzoeken mislukt: {ex.Message}");
        }
        finally
        {
            _locating = null;
            LocateText = null;
            RaiseLocating();
            Rebuild();
        }
    }

    private void RaiseLocating()
    {
        RaisePropertyChanged(nameof(IsLocating));
        RaisePropertyChanged(nameof(NeedsLocating));
        RaisePropertyChanged(nameof(CanRefreshLocations));
    }

    private void Rebuild()
    {
        Packs = [.. _marks.Packs.Select(p => new MarkerPackRow(p.Pack, string.Create(CultureInfo.CurrentCulture, $"{p.Markers} markers")))];
        var world = _catalog.World;
        if (_selected is not { } selected || world is null)
        {
            _view = null;
            Parts = [];
            Route = [];
            Elsewhere = [];
            Next = null;
            ActiveTrail = null;
            _guide = [];
            OverlayRoute = [];
            UpdateCompass();
            RaiseAllPropertiesChanged();
            return;
        }

        var start = _link.State == GameLinkState.Live ? _link.Position!.ToRouteStart() : null;
        _routeMapId = start?.MapId;
        if (selected.Group.Independent)
        {
            foreach (var task in selected.Group.Parts)
            {
                _steps[task.AchievementId] = [ReturnJourney.Locate(selected.Group, task, world)];
            }
        }
        var own = _marks.OwnMarks;
        var view = _view = CollectionPresenter.Build(selected.Group, _steps, _progress.Progress, own, _marks.PackMarkerByStep, world, start);
        CollectionStepRow Row(CollectionStepView step) => new(step, own.ContainsKey(step.Key));

        Parts = [.. view.Parts.Select(p => new CollectionPartRow(p, [.. p.Steps.Select(Row)]))];
        var rows = view.Parts.SelectMany(p => p.Steps).ToDictionary(s => s.Key, Row);
        var route = new List<RouteStopRow>();
        int? map = null;
        if (!view.Route.Any(l => l.Stop.Key == _priority)) _priority = null;
        foreach (var leg in view.Route.OrderByDescending(l => l.Stop.Key == _priority))
        {
            var step = rows[leg.Stop.Key];
            var header = leg.Stop.MapId != map ? step.View.Location.MapName ?? "?" : null;
            map = leg.Stop.MapId;
            var directions = selected.Group.Independent && step.View.Location.Source == LocationSource.RouteArea
                ? ReturnRoutes.Build(step.View.Step, world) : [];
            route.Add(new RouteStopRow(route.Count + 1, step, leg.Teleport is { } t ? $"Travel to {t.Name}" : null, header)
            {
                Directions = directions.Count > 1 ? string.Join(Environment.NewLine, directions.Select((s, i) => $"{i + 1}. {s.Hint}")) : null,
            });
        }

        Route = route;
        Elsewhere = [.. view.Elsewhere.Select(s => rows[s.Key])];
        Next = route.Count > 0 ? route[0].Step : view.Next is { } next ? rows[next.Key] : null;
        ActiveTrail = Next is { View.Location.Source: LocationSource.MarkerPack }
            ? _marks.PackMarkerByStep.GetValueOrDefault(Next.Key)?.Trail : null;
        _guide = selected.Group.Independent && Next is { View.Location.Source: LocationSource.RouteArea } first
            ? ReturnRoutes.Build(first.View.Step, world) : [];
        if (_guideKey != Next?.Key || !HasGuide)
        {
            _guideIndex = 0;
            _allowWaypointAdvance = true;
        }
        _guideKey = Next?.Key;
        if (HasGuide) MoveGuide(0);
        OverlayRoute = [.. route.Where(r => r.Step.View.Location.MapId == Next?.View.Location.MapId).Take(8)];
        UpdateCompass();
        RaiseAllPropertiesChanged();
    }

    /// <summary>Reads the game's position; the route starts again from the player after a change of map.</summary>
    private void Track()
    {
        _link = _game.Read();
        if (_link.State == GameLinkState.Live && _link.Position!.MapId != _routeMapId)
        {
            Rebuild();
            return;
        }

        // A waypoint is a transit stop. Event completion always needs player confirmation or sync.
        if (_allowWaypointAdvance && CanGoForward && _link.Position is { } player && Next is { } next &&
            next.View.Location.Label.EndsWith(" Waypoint", StringComparison.Ordinal) &&
            Compass.Read(player.ToPose(), next.View.Location).DistanceMeters is < 12)
        {
            MoveGuide(1);
        }
        UpdateCompass();
    }

    private void UpdateCompass()
    {
        var compass = CompassPresenter.Describe(_link, Next?.View.Location);
        if (compass == _compass)
        {
            return;
        }

        _compass = compass;
        RaisePropertyChanged(nameof(CompassAngle));
        RaisePropertyChanged(nameof(HasArrow));
        RaisePropertyChanged(nameof(CompassHeadline));
        RaisePropertyChanged(nameof(CompassDetail));
        RaisePropertyChanged(nameof(HasCompassDetail));
    }

    private async Task MarkHereAsync(CollectionStepRow? row)
    {
        if (row is null)
        {
            ShowOverlayNotice("Er is geen open stap om te markeren");
            return;
        }

        var link = _game.Read();
        if (link.State != GameLinkState.Live)
        {
            ShowOverlayNotice("Start Guild Wars 2 en sta op de plek");
            Report(true, "To mark a location, open GW2 and stand at the spot you want to save.");
            return;
        }

        var position = link.Position!;
        if (row.View.Location.MapId is { } mapId && mapId != position.MapId && row.View.Location.Source != LocationSource.None)
        {
            var map = row.View.Location.MapName ?? "een andere map";
            ShowOverlayNotice($"Je bent niet in {map}");
            Report(true, $"\"{row.Name}\" hoort bij {map}; je staat nu ergens anders. Ga naar de plek en markeer opnieuw.");
            return;
        }

        try
        {
            var step = row.View.Step;
            await _marks.SetOwnMarkAsync(position.ToMark(step.AchievementId, step.Bit.Index, _time.GetUtcNow()));
            ShowOverlayNotice($"Plek bewaard voor {row.Name}");
            Report(false, $"Je plek is bewaard bij \"{row.Name}\". Die gaat voortaan voor de wiki en marker packs.");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DbException)
        {
            Report(true, $"De markering kon niet worden opgeslagen: {ex.Message}");
        }
    }

    private async Task RemoveMarkAsync(CollectionStepRow? row, bool inOverlay = false)
    {
        if (row is not { HasOwnMark: true })
        {
            return;
        }

        try
        {
            await _marks.RemoveOwnMarkAsync(row.View.Step.AchievementId, row.View.Step.Bit.Index);
            Report(false, $"De eigen markering van \"{row.Name}\" is verwijderd; de plek komt weer van de wiki of een marker pack.");
            if (inOverlay)
            {
                ShowOverlayNotice($"Markering van {row.Name} gewist");
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DbException)
        {
            Report(true, $"Verwijderen is mislukt: {ex.Message}");
        }
    }

    private async Task RemovePackAsync(MarkerPackRow? pack)
    {
        if (pack is null)
        {
            return;
        }

        try
        {
            await _marks.RemovePackAsync(pack.Name);
            Report(false, $"De markers van \"{pack.Name}\" zijn verwijderd.");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or DbException)
        {
            Report(true, $"Verwijderen is mislukt: {ex.Message}");
        }
    }

    private void Copy(string? waypoint, bool inOverlay)
    {
        if (string.IsNullOrEmpty(waypoint))
        {
            return;
        }

        ClipboardRequested?.Invoke(this, new ClipboardRequest(waypoint, error =>
        {
            if (inOverlay)
            {
                ShowOverlayNotice(error is null ? $"Waypoint {waypoint} gekopieerd" : "Kopiëren mislukt, probeer het nog eens");
            }
            else
            {
                Report(error is not null, error is null
                    ? $"Waypoint {waypoint} gekopieerd. Plak hem in de chat van het spel."
                    : $"Kopiëren naar het klembord is niet gelukt. Probeer het nog eens. ({error})");
            }
        }));
    }

    private void Set<T>(ref T field, T value, params string[] names)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        foreach (var name in names)
        {
            RaisePropertyChanged(name);
        }
    }
}
