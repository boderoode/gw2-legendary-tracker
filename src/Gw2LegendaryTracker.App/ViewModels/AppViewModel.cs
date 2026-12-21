using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using Gw2LegendaryTracker.Core.Logging;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Core.State;
using Gw2LegendaryTracker.Core.Sync;

namespace Gw2LegendaryTracker.App.ViewModels;

/// <summary>
/// View model shared by the main window and the overlay. Both windows bind to the same instance,
/// so a change made in one is visible in the other without extra plumbing.
/// </summary>
/// <summary>The sections of the expanded overlay.</summary>
public enum OverlayTab
{
    Needs,
    Parts,
    Tree,
}

/// <summary>The sections of the expanded overlay in Masteries mode.</summary>
public enum OverlayMasteryTab
{
    Phase,
    Phases,
}

public sealed class AppViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan OpacityPersistDelay = TimeSpan.FromMilliseconds(300);

    private readonly AppState _state;
    private readonly ConnectionService _connection;
    private readonly SyncService _sync;
    private readonly IAppLog _log;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _opacityTimer;
    private double? _pendingOpacity;
    private int? _pendingMainTab;
    private string? _pendingMode;
    private bool _isOverlayVisible;
    private string? _hotkeyError;
    private string? _markHotkeyError;
    private string? _errorMessage;
    private bool _hasApiKey;
    private bool _isBusy;
    private string? _connectMessage;
    private bool _connectMessageIsError;

    public AppViewModel(
        AppState state,
        ConnectionService connection,
        SyncService sync,
        InventoryViewModel inventory,
        GoalsViewModel goals,
        RecipeDataViewModel recipeData,
        DataTransferViewModel dataTransfer,
        AcquisitionsViewModel acquisitions,
        MasteriesViewModel masteries,
        CollectionsViewModel collections,
        IAppLog log,
        Dispatcher dispatcher)
    {
        Inventory = inventory;
        Masteries = masteries;
        Collections = collections;
        Goals = goals;
        RecipeData = recipeData;
        DataTransfer = dataTransfer;
        Acquisitions = acquisitions;
        _log = log;
        _state = state;
        Home = new HomeViewModel(state.Settings.Session, session => Persist(s => s with { Session = session }));
        _connection = connection;
        _sync = sync;
        _dispatcher = dispatcher;
        Dps = new DpsViewModel(dispatcher);
        ToggleMeterCommand = new RelayCommand(() =>
        {
            _meterDetails = !_meterDetails;
            RaisePropertyChanged(nameof(IsMiniMeter));
        });
        ShowDpsCommand = new RelayCommand(() =>
        {
            IsDpsMode = true;
            if (!IsOverlayVisible)
            {
                OverlayToggleRequested?.Invoke(this, EventArgs.Empty);
            }
        });
        _opacityTimer = new DispatcherTimer(OpacityPersistDelay, DispatcherPriority.Background, OnOpacityTimerTick, dispatcher)
        {
            IsEnabled = false,
        };

        _state.SettingsChanged += OnSettingsChanged;
        _state.SyncStatusChanged += OnSyncStatusChanged;

        ToggleOverlayCommand = new RelayCommand(() => OverlayToggleRequested?.Invoke(this, EventArgs.Empty));
        ShowMainWindowCommand = new RelayCommand(() => MainWindowRequested?.Invoke(this, EventArgs.Empty));
        OpenFashionStudioCommand = new RelayCommand(() => FashionStudioRequested?.Invoke(this, EventArgs.Empty));
        ToggleExpandedCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        HideOverlayCommand = new RelayCommand(() => OverlayHideRequested?.Invoke(this, EventArgs.Empty));
        SyncNowCommand = new RelayCommand(() => _ = SyncAsync());
        Masteries.SyncRequested += OnMasteriesSyncRequested;
        Collections.SyncRequested += OnCollectionsSyncRequested;
        Masteries.PropertyChanged += OnOverlayNoticeChanged;
        Collections.PropertyChanged += OnOverlayNoticeChanged;
        OpenAccountTabCommand = new RelayCommand(() => OpenTracker(MainTabs.Account));
        OpenTrackerCommand = new RelayCommand<string>(OpenTracker);
        HomeCommand = new RelayCommand(() =>
        {
            Home.Reset();
            IsHome = true;
            RaisePropertyChanged(nameof(IsHome));
        });
        ShowMasteriesInMainWindowCommand = new RelayCommand(() =>
        {
            OpenTracker(MainTabs.Masteries);
            MainWindowRequested?.Invoke(this, EventArgs.Empty);
        });
        ShowCollectionsInMainWindowCommand = new RelayCommand(() =>
        {
            OpenTracker(MainTabs.Collections);
            MainWindowRequested?.Invoke(this, EventArgs.Empty);
        });
        MarkHereCommand = new RelayCommand(() => _ = Collections.MarkNextHereAsync());
    }

    public ICommand OpenAccountTabCommand { get; }

    public HomeViewModel Home { get; }

    public bool IsHome { get; private set; } = true;

    public ICommand HomeCommand { get; }

    public ICommand OpenTrackerCommand { get; }

    private void OpenTracker(string name)
    {
        SelectedMainTabIndex = MainTabs.IndexOf(name);
        IsHome = false;
        RaisePropertyChanged(nameof(IsHome));
    }

    /// <summary>From the overlay: open the main window on the Collections tab, where a collection is chosen.</summary>
    public ICommand ShowCollectionsInMainWindowCommand { get; }

    /// <summary>"Markeer hier": the hotkey and the overlay's button save the player's position for the next step.</summary>
    public ICommand MarkHereCommand { get; }

    public CollectionsViewModel Collections { get; }

    /// <summary>The overlay footer's short confirmation, from the mode that is shown.</summary>
    public string? OverlayNotice => IsMasteryMode ? Masteries.OverlayNotice : IsCollectionMode ? Collections.OverlayNotice : null;

    public bool HasOverlayNotice => OverlayNotice is not null;

    public bool ShowSyncFooter => !HasOverlayNotice && !IsDpsMode;

    public string MarkHotkeyText => FormatHotkey(Overlay.MarkHotkey);

    public string? MarkHotkeyError
    {
        get => _markHotkeyError;
        set
        {
            _markHotkeyError = value;
            RaisePropertyChanged(nameof(MarkHotkeyError));
            RaisePropertyChanged(nameof(HasMarkHotkeyError));
        }
    }

    public bool HasMarkHotkeyError => _markHotkeyError is not null;

    /// <summary>The app registers the "markeer hier" hotkey again after it was changed.</summary>
    public event EventHandler<HotkeyGesture>? MarkHotkeyChanged;

    /// <summary>Takes a new "markeer hier" combination: checked, stored, and registered again by the app.</summary>
    public void SetMarkHotkey(HotkeyGesture gesture)
    {
        if (Overlay.CheckMarkHotkey(gesture) is { } problem)
        {
            MarkHotkeyError = problem;
            return;
        }

        MarkHotkeyError = null;
        Persist(s => s with { Overlay = s.Overlay with { MarkHotkey = gesture } });
        MarkHotkeyChanged?.Invoke(this, gesture);
    }

    /// <summary>From the overlay: open the main window on the Masteries tab, where a plan is imported.</summary>
    public ICommand ShowMasteriesInMainWindowCommand { get; }

    /// <summary>The open main tab; remembered across restarts.</summary>
    public int SelectedMainTabIndex
    {
        get => _pendingMainTab ?? MainTabs.IndexOf(_state.Settings.SelectedMainTab);
        set
        {
            if (value < 0 || value >= MainTabs.All.Count || value == SelectedMainTabIndex)
            {
                return;
            }

            // Shown at once; the stored value follows when the save has landed.
            _pendingMainTab = value;
            RaisePropertyChanged(nameof(SelectedMainTabIndex));
            Persist(s => s with { SelectedMainTab = MainTabs.All[value] });
        }
    }

    public event EventHandler? OverlayToggleRequested;

    public event EventHandler? OverlayHideRequested;

    public event EventHandler? MainWindowRequested;

    public event EventHandler? FashionStudioRequested;

    public ICommand ToggleOverlayCommand { get; }

    public ICommand ShowDpsCommand { get; }

    public DpsViewModel Dps { get; }
    private bool _meterDetails;
    public bool IsMiniMeter => IsDpsMode && !_meterDetails;
    public ICommand ToggleMeterCommand { get; }

    public ICommand ShowMainWindowCommand { get; }

    public ICommand OpenFashionStudioCommand { get; }

    public ICommand ToggleExpandedCommand { get; }

    public ICommand HideOverlayCommand { get; }

    public ICommand SyncNowCommand { get; }

    public InventoryViewModel Inventory { get; }

    public GoalsViewModel Goals { get; }

    public RecipeDataViewModel RecipeData { get; }

    public DataTransferViewModel DataTransfer { get; }

    public AcquisitionsViewModel Acquisitions { get; }

    public MasteriesViewModel Masteries { get; }

    /// <summary>Shown in the main window so a problem report can say which version it is about.</summary>
    public string AppVersion { get; } = AppInfo.Version;

    public OverlaySettings Overlay => _state.Settings.Overlay;

    public double Opacity
    {
        get => _pendingOpacity ?? Overlay.Opacity;
        set
        {
            _pendingOpacity = Math.Clamp(value, OverlaySettings.MinOpacity, OverlaySettings.MaxOpacity);
            RaisePropertyChanged(nameof(Opacity));
            _opacityTimer.Stop();
            _opacityTimer.Start();
        }
    }

    public bool IsExpanded
    {
        get => Overlay.IsExpanded;
        set => Persist(s => s with { Overlay = s.Overlay with { IsExpanded = value } });
    }

    public bool IsLocked
    {
        get => Overlay.IsLocked;
        set => Persist(s => s with { Overlay = s.Overlay with { IsLocked = value } });
    }

    public bool IsClickThrough
    {
        get => Overlay.IsClickThrough;
        set => Persist(s => s with { Overlay = s.Overlay with { IsClickThrough = value } });
    }

    public bool ShowOverlayOnStartup
    {
        get => Overlay.ShowOnStartup;
        set => Persist(s => s with { Overlay = s.Overlay with { ShowOnStartup = value } });
    }

    /// <summary>How many materials the compact overlay lists.</summary>
    public int VisibleMaterialCount
    {
        get => Overlay.VisibleMaterialCount;
        set => Persist(s => s with { Overlay = s.Overlay with { VisibleMaterialCount = value } });
    }

    private OverlayTab _overlayTab = OverlayTab.Needs;

    public bool IsNeedsTab
    {
        get => _overlayTab == OverlayTab.Needs;
        set => SelectTab(value, OverlayTab.Needs);
    }

    public bool IsPartsTab
    {
        get => _overlayTab == OverlayTab.Parts;
        set => SelectTab(value, OverlayTab.Parts);
    }

    public bool IsTreeTab
    {
        get => _overlayTab == OverlayTab.Tree;
        set => SelectTab(value, OverlayTab.Tree);
    }

    /// <summary>The overlay shows the Legendaries (the default).</summary>
    public bool IsLegendaryMode
    {
        get => !IsMasteryMode && !IsCollectionMode && !IsDpsMode;
        set => SelectMode(value, OverlayModes.Legendaries);
    }

    /// <summary>The overlay shows the mastery plan. Remembered across restarts.</summary>
    public bool IsMasteryMode
    {
        get => OverlayModes.IsMasteries(_pendingMode ?? Overlay.Mode);
        set => SelectMode(value, OverlayModes.Masteries);
    }

    /// <summary>The overlay shows the collection's next step and the compass. Remembered across restarts.</summary>
    public bool IsCollectionMode
    {
        get => OverlayModes.IsCollections(_pendingMode ?? Overlay.Mode);
        set => SelectMode(value, OverlayModes.Collections);
    }

    /// <summary>What the overlay shows now, as stored ("legendaries" when nothing else is chosen).</summary>
    private string ShownMode => _pendingMode ?? Overlay.Mode ?? OverlayModes.Legendaries;

    public bool IsDpsMode
    {
        get => ShownMode == OverlayModes.Dps;
        set => SelectMode(value, OverlayModes.Dps);
    }

    private OverlayMasteryTab _masteryTab = OverlayMasteryTab.Phase;

    public bool IsPhaseTab
    {
        get => _masteryTab == OverlayMasteryTab.Phase;
        set => SelectMasteryTab(value, OverlayMasteryTab.Phase);
    }

    public bool IsPhasesTab
    {
        get => _masteryTab == OverlayMasteryTab.Phases;
        set => SelectMasteryTab(value, OverlayMasteryTab.Phases);
    }

    /// <summary>In the expanded overlay: only list what is still missing.</summary>
    public bool OverlayShowOnlyMissing
    {
        get => Overlay.ShowOnlyMissing;
        set => Persist(s => s with { Overlay = s.Overlay with { ShowOnlyMissing = value } });
    }

    public bool AutoHideEnabled
    {
        get => Overlay.AutoHideSeconds is not null;
        set => Persist(s => s with { Overlay = s.Overlay with { AutoHideSeconds = value ? 10 : null } });
    }

    public bool IsOverlayVisible
    {
        get => _isOverlayVisible;
        set
        {
            if (_isOverlayVisible != value)
            {
                _isOverlayVisible = value;
                RaisePropertyChanged(nameof(IsOverlayVisible));
                UpdateTracking();
            }
        }
    }

    public string HotkeyText => FormatHotkey(Overlay.ToggleHotkey);

    public string? HotkeyError
    {
        get => _hotkeyError;
        set
        {
            _hotkeyError = value;
            RaisePropertyChanged(nameof(HotkeyError));
            RaisePropertyChanged(nameof(HasHotkeyError));
        }
    }

    public bool HasHotkeyError => _hotkeyError is not null;

    /// <summary>Last failure to persist a setting; shown so a failed save is never silent.</summary>
    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            _errorMessage = value;
            RaisePropertyChanged(nameof(ErrorMessage));
            RaisePropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => _errorMessage is not null;

    public SyncPhase SyncPhase => _state.SyncStatus.Phase;

    /// <summary>The full status text, for the main window and for tooltips.</summary>
    public string SyncText => SyncStatusPresenter.LongText(_state.SyncStatus, _hasApiKey);

    public string FractalRewardText => _state.SyncStatus switch
    {
        { PersonalFractalLevel: { } level } when HasApiKey => $"Account reward level  ·  {level}",
        { Phase: SyncPhase.Syncing } => "Syncing reward level…",
        { Phase: SyncPhase.Failed } => "Reward level unavailable",
        _ => "Sync with progression access for your reward level",
    };

    /// <summary>The short status text for the overlay, e.g. "Bijgewerkt 12:41".</summary>
    public string SyncShortText => SyncStatusPresenter.ShortText(_state.SyncStatus, _hasApiKey);

    public bool HasApiKey
    {
        get => _hasApiKey;
        private set
        {
            _hasApiKey = value;
            RaisePropertyChanged(nameof(HasApiKey));
            RaisePropertyChanged(nameof(NeedsApiKey));
            RaisePropertyChanged(nameof(FractalRewardText));
            RaisePropertyChanged(nameof(SyncText));
            RaisePropertyChanged(nameof(SyncShortText));
        }
    }

    public bool NeedsApiKey => !_hasApiKey;

    /// <summary>True while a key is being checked, so the button cannot be pressed twice.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            _isBusy = value;
            RaisePropertyChanged(nameof(IsBusy));
            RaisePropertyChanged(nameof(IsNotBusy));
        }
    }

    public bool IsNotBusy => !_isBusy;

    public string? ConnectMessage
    {
        get => _connectMessage;
        private set
        {
            _connectMessage = value;
            RaisePropertyChanged(nameof(ConnectMessage));
            RaisePropertyChanged(nameof(HasConnectMessage));
        }
    }

    public bool HasConnectMessage => _connectMessage is not null;

    public bool ConnectMessageIsError
    {
        get => _connectMessageIsError;
        private set
        {
            _connectMessageIsError = value;
            RaisePropertyChanged(nameof(ConnectMessageIsError));
        }
    }

    /// <summary>Loads connection state and syncs in the background; offline start-up still shows stored data.</summary>
    public async Task InitializeAsync()
    {
        // The key state must be known before the first goal is selected, or the first selection would not fetch anything.
        await RecipeData.InitializeAsync();
        await Goals.InitializeAsync();
        await Masteries.InitializeAsync();
        await Collections.InitializeAsync();
        UpdateTracking();
        await _sync.RestoreStatusAsync();
        HasApiKey = await _connection.HasKeyAsync();
        if (HasApiKey)
        {
            _ = SyncAsync();
        }
    }

    public async Task ConnectAsync(string? apiKey)
    {
        IsBusy = true;
        ConnectMessage = "Key controleren…";
        ConnectMessageIsError = false;
        try
        {
            var result = await _connection.ConnectAsync(apiKey);
            ConnectMessage = result.IsConnected ? $"{result.Message} Gegevens worden opgehaald…" : result.Message;
            ConnectMessageIsError = !result.IsConnected;
            HasApiKey = result.IsConnected;
            _log.Info(result.IsConnected ? "GW2-key gecontroleerd: verbonden" : $"GW2-key geweigerd: {result.Message}");
            if (result.IsConnected)
            {
                _ = SyncAsync();
            }
        }
        catch (Exception ex)
        {
            // e.g. the encrypted key file could not be written.
            ConnectMessage = $"De key kon niet veilig worden opgeslagen: {ex.Message}";
            ConnectMessageIsError = true;
            _log.Failure("GW2-key opslaan mislukt", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task DisconnectAsync()
    {
        try
        {
            await _connection.DisconnectAsync();
            _log.Info("GW2-key verwijderd");
            HasApiKey = false;
            ConnectMessage = "De key is verwijderd van deze computer.";
            ConnectMessageIsError = false;
            _state.ReportSyncStatus(new SyncStatus(SyncPhase.Idle, _state.SyncStatus.LastSuccessUtc));
        }
        catch (Exception ex)
        {
            ConnectMessage = $"De key kon niet worden verwijderd: {ex.Message}";
            ConnectMessageIsError = true;
        }
    }

    private async Task SyncAsync()
    {
        try
        {
            await _sync.SyncAsync();
        }
        catch (Exception ex)
        {
            // SyncService reports API and storage failures itself; this catches anything unforeseen (e.g. the key store).
            _state.ReportSyncStatus(new SyncStatus(SyncPhase.Failed, _state.SyncStatus.LastSuccessUtc, ex.Message));
        }
    }

    private void OnMasteriesSyncRequested(object? sender, EventArgs e)
    {
        if (HasApiKey)
        {
            _ = RefreshMasteriesAsync();
        }
    }

    /// <summary>Only the mastery data, not the whole account: a new plan may use achievements whose progress is unknown.</summary>
    private async Task RefreshMasteriesAsync()
    {
        try
        {
            await _sync.RefreshMasteriesAsync();
        }
        catch (Exception ex)
        {
            // MasteryProgressService reports API and storage failures itself; this catches anything unforeseen (e.g. the key store).
            _log.Failure("Mastery-gegevens verversen mislukt", ex);
        }
    }

    private void SelectMode(bool selected, string mode)
    {
        // As with the tabs: only the newly checked radio button counts.
        if (!selected || mode == ShownMode)
        {
            return;
        }

        // Shown at once, like the main tab; the stored value follows when the save has landed, and a quick second
        // click is compared with what is shown, not with what is still being saved.
        _pendingMode = mode;
        Masteries.ClearOverlayNotice();
        Collections.ClearOverlayNotice();
        RaisePropertyChanged(nameof(IsMasteryMode));
        RaisePropertyChanged(nameof(IsCollectionMode));
        RaisePropertyChanged(nameof(IsDpsMode));
        _meterDetails = false;
        RaisePropertyChanged(nameof(IsMiniMeter));
        RaisePropertyChanged(nameof(ShowSyncFooter));
        RaisePropertyChanged(nameof(IsLegendaryMode));
        RaisePropertyChanged(nameof(OverlayNotice));
        RaisePropertyChanged(nameof(HasOverlayNotice));
        UpdateTracking();
        Persist(s => s with { Overlay = s.Overlay with { Mode = mode } });
    }

    /// <summary>The game's position is only read while the overlay is visible and shows the collection.</summary>
    private void UpdateTracking()
    {
        Collections.IsTracking = IsOverlayVisible && IsCollectionMode;
        Dps.SetActive(IsOverlayVisible && IsDpsMode);
    }

    private void OnOverlayNoticeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MasteriesViewModel.OverlayNotice) or "")
        {
            RaisePropertyChanged(nameof(OverlayNotice));
            RaisePropertyChanged(nameof(HasOverlayNotice));
            RaisePropertyChanged(nameof(ShowSyncFooter));
        }
    }

    private void OnCollectionsSyncRequested(object? sender, EventArgs e)
    {
        if (HasApiKey)
        {
            _ = RefreshCollectionsAsync();
        }
    }

    private async Task RefreshCollectionsAsync()
    {
        try
        {
            await _sync.RefreshCollectionsAsync();
        }
        catch (Exception ex)
        {
            // CollectionProgressService reports API and storage failures itself; this catches anything unforeseen.
            _log.Failure("Collectievoortgang verversen mislukt", ex);
        }
    }

    private void SelectMasteryTab(bool selected, OverlayMasteryTab tab)
    {
        if (!selected || _masteryTab == tab)
        {
            return;
        }

        _masteryTab = tab;
        RaisePropertyChanged(nameof(IsPhaseTab));
        RaisePropertyChanged(nameof(IsPhasesTab));
    }

    private void SelectTab(bool selected, OverlayTab tab)
    {
        // A radio button reports "unchecked" for the tab being left; only the newly checked one changes the view.
        if (!selected || _overlayTab == tab)
        {
            return;
        }

        _overlayTab = tab;
        RaisePropertyChanged(nameof(IsNeedsTab));
        RaisePropertyChanged(nameof(IsPartsTab));
        RaisePropertyChanged(nameof(IsTreeTab));
    }

    public void Dispose()
    {
        _opacityTimer.Stop();
        _state.SettingsChanged -= OnSettingsChanged;
        Dps.Dispose();
        _state.SyncStatusChanged -= OnSyncStatusChanged;
        Masteries.SyncRequested -= OnMasteriesSyncRequested;
        Collections.SyncRequested -= OnCollectionsSyncRequested;
        Masteries.PropertyChanged -= OnOverlayNoticeChanged;
        Collections.PropertyChanged -= OnOverlayNoticeChanged;
        Masteries.Dispose();
        Collections.Dispose();
        Inventory.Dispose();
        Acquisitions.Dispose();
        RecipeData.Dispose();
        Goals.Dispose();
    }

    /// <summary>Persists window bounds chosen by the user (move/resize).</summary>
    public void SaveOverlayBounds(OverlayBounds bounds) =>
        Persist(s => s with { Overlay = s.Overlay with { Bounds = bounds } });

    private static string FormatHotkey(HotkeyGesture gesture)
    {
        var parts = new List<string>(4);
        if (gesture.Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (gesture.Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (gesture.Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        parts.Add(System.Windows.Input.KeyInterop.KeyFromVirtualKey(gesture.VirtualKey).ToString());
        return string.Join("+", parts);
    }

    private void Persist(Func<AppSettings, AppSettings> change) => _ = PersistAsync(change);

    private async Task PersistAsync(Func<AppSettings, AppSettings> change)
    {
        try
        {
            await _state.UpdateAsync(change);
            await _dispatcher.InvokeAsync(() => ErrorMessage = null);
        }
        catch (Exception ex)
        {
            // Fire-and-forget callers cannot observe the failure, so surface every persistence error in the UI.
            await _dispatcher.InvokeAsync(() =>
            {
                ErrorMessage = $"Could not save your settings: {ex.Message}";
                RaiseAllPropertiesChanged();
            });
        }
    }

    private void OnOpacityTimerTick(object? sender, EventArgs e)
    {
        _opacityTimer.Stop();
        if (_pendingOpacity is { } opacity)
        {
            _ = PersistOpacityAsync(opacity);
        }
    }

    private async Task PersistOpacityAsync(double opacity)
    {
        await PersistAsync(s => s with { Overlay = s.Overlay with { Opacity = opacity } });
        await _dispatcher.InvokeAsync(() =>
        {
            // A newer slider value may have arrived while saving; only release the value we just stored.
            if (!_opacityTimer.IsEnabled && _pendingOpacity == opacity)
            {
                _pendingOpacity = null;
                RaisePropertyChanged(nameof(Opacity));
            }
        });
    }

    private void OnSettingsChanged(object? sender, AppSettings settings) =>
        _dispatcher.InvokeAsync(() =>
        {
            // Keep the in-flight slider value until the debounced save has landed.
            if (!_opacityTimer.IsEnabled)
            {
                _pendingOpacity = null;
            }

            if (_pendingMainTab is { } tab && MainTabs.IndexOf(settings.SelectedMainTab) == tab)
            {
                _pendingMainTab = null;
            }

            // Only the save of the chosen mode ends the wait; another setting saved meanwhile does not.
            if (_pendingMode is { } mode && (settings.Overlay.Mode ?? OverlayModes.Legendaries) == mode)
            {
                _pendingMode = null;
            }

            RaiseAllPropertiesChanged();
            UpdateTracking();
        });

    private void OnSyncStatusChanged(object? sender, SyncStatus status) =>
        _dispatcher.InvokeAsync(() =>
        {
            RaisePropertyChanged(nameof(SyncPhase));
            RaisePropertyChanged(nameof(FractalRewardText));
            RaisePropertyChanged(nameof(SyncText));
            RaisePropertyChanged(nameof(SyncShortText));
        });
}
