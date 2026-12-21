using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Gw2LegendaryTracker.App.Services;
using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.App.Views;
using Gw2LegendaryTracker.Core.Acquisition;
using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Cosmetics;
using Gw2LegendaryTracker.Core.Crafting;
using Gw2LegendaryTracker.Core.Crafting.Forge;
using Gw2LegendaryTracker.Core.Export;
using Gw2LegendaryTracker.Core.Goals;
using Gw2LegendaryTracker.Core.Gw2;
using Gw2LegendaryTracker.Core.Inventory;
using Gw2LegendaryTracker.Core.Items;
using Gw2LegendaryTracker.Core.Logging;
using Gw2LegendaryTracker.Core.Masteries;
using Gw2LegendaryTracker.Core.State;
using Gw2LegendaryTracker.Core.Sync;
using Gw2LegendaryTracker.Core.Trading;
using Gw2LegendaryTracker.Infrastructure.Gw2;
using Gw2LegendaryTracker.Infrastructure.Logging;
using Gw2LegendaryTracker.Infrastructure.Mumble;
using Gw2LegendaryTracker.Infrastructure.Security;
using Gw2LegendaryTracker.Infrastructure.Persistence;

namespace Gw2LegendaryTracker.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "WPF Application has a fixed lifetime; resources are released in OnExit.")]
public partial class App : Application
{
    private Mutex? _singleInstance;
    private bool _ownsMutex;
    private AppState? _state;
    private AppViewModel? _viewModel;
    private HttpClient? _http;
    private HttpClient? _forgeHttp;
    private GoalService? _goalService;
    private PlanningService? _planning;
    private AcquisitionService? _acquisitions;
    private MasteryPlanService? _masteryPlans;
    private MasteryProgressService? _masteryProgress;
    private HttpClient? _wikiHttp;
    private WikiClient? _wiki;
    private CollectionProgressService? _collectionProgress;
    private MarkService? _marks;
    private MumbleLinkReader? _mumble;
    private HotkeyService? _hotkey;
    private HotkeyService? _markHotkey;
    private OverlayController? _overlay;
    private CombatMonitor? _combatMonitor;
    private FashionStudioWindow? _fashionStudio;
    private FileAppLog? _log;
    private readonly List<DateTimeOffset> _recentFailures = [];

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A second instance would fight over the global hotkey and the database.
        _singleInstance = new Mutex(initiallyOwned: true, "Gw2LegendaryTracker.SingleInstance", out var isFirstInstance);
        _ownsMutex = isFirstInstance;
        if (!isFirstInstance)
        {
            MessageBox.Show("GW2 Legendary Tracker draait al.", "GW2 Legendary Tracker", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _log = new FileAppLog(DataPath("logs"));
        _log.Info($"Start, versie {AppInfo.Version}, {Environment.OSVersion}");
        RegisterExceptionHandlers();

        try
        {
            await StartAsync(e.Args.Contains("--dps", StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            // Startup failures (e.g. unreadable database) must be visible; there is no window to report them in yet.
            _log.Failure("Starten mislukt", ex);
            MessageBox.Show(
                $"De applicatie kon niet starten:\n\n{ex.Message}\n\nDetails staan in het logbestand in:\n{_log.Directory}",
                "GW2 Legendary Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _log?.Info("Afgesloten");
        _overlay?.Dispose();
        _combatMonitor?.Dispose();
        _hotkey?.Dispose();
        _markHotkey?.Dispose();
        _viewModel?.Dispose();
        _collectionProgress?.Dispose();
        _marks?.Dispose();
        _mumble?.Dispose();
        _wiki?.Dispose();
        _wikiHttp?.Dispose();
        _acquisitions?.Dispose();
        _planning?.Dispose();
        _goalService?.Dispose();
        _masteryProgress?.Dispose();
        _masteryPlans?.Dispose();
        _http?.Dispose();
        _forgeHttp?.Dispose();
        _state?.Dispose();
        if (_ownsMutex)
        {
            _singleInstance?.ReleaseMutex();
        }

        _singleInstance?.Dispose();

        base.OnExit(e);
    }

    /// <summary>
    /// Last line of defence: unexpected errors are logged and reported instead of silently closing the app.
    /// Everything is stored before it is shown, so continuing is safe; after repeated failures the app stops.
    /// </summary>
    private void RegisterExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            _log?.Failure("Niet-afgehandelde fout in een achtergrondtaak", e.Exception);
            e.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            _log?.Failure("Fatale fout, de app stopt", e.ExceptionObject as Exception);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Failure("Onverwachte fout in het scherm", e.Exception);
        e.Handled = true;

        var now = DateTimeOffset.UtcNow;
        _recentFailures.RemoveAll(at => now - at > TimeSpan.FromMinutes(1));
        _recentFailures.Add(now);

        var folder = _log?.Directory ?? "het logbestand";
        if (_recentFailures.Count >= 3)
        {
            MessageBox.Show(
                $"Er blijven fouten optreden, dus de app sluit af. Je gegevens zijn bewaard.\n\nDetails staan in het logbestand in:\n{folder}",
                "GW2 Legendary Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        MessageBox.Show(
            $"Er ging iets onverwachts mis. Je gegevens zijn veilig: alles wordt direct opgeslagen.\n\nDetails staan in het logbestand in:\n{folder}\n(In het hoofdvenster vind je een knop om die map te openen.)",
            "GW2 Legendary Tracker",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private static string DataPath(string fileName) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Gw2LegendaryTracker",
        fileName);

    private async Task StartAsync(bool showDps)
    {
        var database = new SqliteDatabase(DataPath("tracker.db"));
        await database.MigrateAsync();
        _state = await AppState.LoadAsync(new SqliteSettingsStore(database));
        var log = _log ?? throw new InvalidOperationException("The log is created before the app starts.");
        _state.SyncStatusChanged += (_, status) =>
        {
            if (status.Phase == SyncPhase.Failed)
            {
                log.Warning($"Synchronisatie mislukt: {status.Error}");
            }
            else if (status.Phase == SyncPhase.Succeeded)
            {
                log.Info("Synchronisatie gelukt");
            }
        };

        _http = new HttpClient { BaseAddress = new Uri("https://api.guildwars2.com/"), Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Gw2LegendaryTracker/0.1");
        var api = new Gw2ApiClient(_http);
        var keys = new DpapiApiKeyStore(DataPath("apikey.bin"));
        var inventory = new InventoryProvider();
        var masteryCatalog = new MasteryCatalog(api, new SqliteMasteryDefinitionStore(database));
        var masteryPlans = _masteryPlans = new MasteryPlanService(new SqliteMasteryPlanStore(database), masteryCatalog);
        var masteryProgress = _masteryProgress = new MasteryProgressService(api, new SqliteMasteryProgressStore(database), masteryCatalog, () => masteryPlans.AchievementIds);

        // Collections: steps from the API, places from the wiki (its MediaWiki API, asked politely and kept locally), the
        // player's position from the game's MumbleLink (read only).
        _wikiHttp = new HttpClient { BaseAddress = new Uri(WikiClient.BaseAddress), Timeout = TimeSpan.FromSeconds(30) };
        _wiki = new WikiClient(_wikiHttp, AppInfo.Version);
        var collectionStore = new SqliteCollectionStore(database);
        var collectionCatalog = new CollectionCatalog(api, collectionStore, _wiki);
        var collectionProgress = _collectionProgress = new CollectionProgressService(api, collectionStore, collectionCatalog);
        var marks = _marks = new MarkService(new SqliteMarkStore(database));
        _mumble = new MumbleLinkReader();

        var sync = new SyncService(api, keys, new SqliteSnapshotStore(database), _state, inventory, masteries: masteryProgress, collections: collectionProgress);
        var catalog = new ItemCatalog(api, new SqliteItemInfoStore(database));

        _goalService = new GoalService(new SqliteGoalStore(database));
        _planning = new PlanningService(_goalService, inventory);
        _acquisitions = new AcquisitionService(new SqliteAcquisitionStore(database));
        var currencyCatalog = new CurrencyCatalog(api);
        var recipes = new RecipeCatalog(api, new SqliteRecipeStore(database));
        var goals = new GoalsViewModel(
            _goalService,
            _planning,
            new LegendaryCatalog(api, new SqliteLegendaryStore(database)),
            catalog,
            currencyCatalog,
            new PriceCatalog(api, new SqlitePriceStore(database)),
            inventory,
            _state,
            Dispatcher);

        // gw2treasures: the Mystic Forge recipes of Legendaries, which the official API does not have.
        _forgeHttp = new HttpClient { BaseAddress = new Uri("https://api.gw2treasures.com/"), Timeout = TimeSpan.FromSeconds(30) };
        _forgeHttp.DefaultRequestHeaders.UserAgent.ParseAdd("Gw2LegendaryTracker/0.1");
        var forgeClient = new ForgeApiClient(_forgeHttp);
        var forgeKeys = new DpapiApiKeyStore(DataPath("forgekey.bin"));
        var forge = new ForgeRecipeCatalog(forgeClient, forgeKeys, new SqliteForgeRecipeStore(database), api);
        var provider = new RecipeBookProvider(recipes, forge, token => LocalRecipeFiles.LoadAsync(RecipeFolders(), token), _acquisitions);
        var recipeData = new RecipeDataViewModel(new ForgeConnectionService(forgeClient, forgeKeys), forge, provider, _planning, goals, _acquisitions, log, Dispatcher);
        var userData = new UserDataTransferService(_state, _goalService, acquisitions: _acquisitions, masteryPlans: masteryPlans, masteryCatalog: masteryCatalog, marks: marks);
        var transfer = new DataTransferViewModel(userData, log, DataPath("backups"), log is FileAppLog file ? file.Directory : DataPath("logs"));

        _viewModel = new AppViewModel(
            _state,
            new ConnectionService(api, keys),
            sync,
            new InventoryViewModel(inventory, catalog, Dispatcher),
            goals,
            recipeData,
            transfer,
            new AcquisitionsViewModel(_acquisitions, currencyCatalog, catalog, DataPath("recipes"), Dispatcher),
            new MasteriesViewModel(masteryPlans, masteryCatalog, masteryProgress, userData, log, DataPath("backups"), Dispatcher),
            new CollectionsViewModel(collectionCatalog, collectionProgress, marks, _mumble, _state, log, Dispatcher),
            log,
            Dispatcher);
        _viewModel.Dps.ReadCombat = _mumble.ReadCombatFlag;
        _overlay = new OverlayController(_viewModel);

        _combatMonitor = new CombatMonitor();
        _combatMonitor.Resume();
        var mainWindow = new MainWindow(_combatMonitor)
        {
            DataContext = _viewModel,
            ReadWeapons = async (character, token) =>
            {
                var key = await keys.LoadAsync(token);
                return string.IsNullOrWhiteSpace(key) ? null : await api.GetEquippedWeaponsAsync(key, character, token);
            },
            ReadEquipped = async (character, token) =>
            {
                var key = await keys.LoadAsync(token);
                if (string.IsNullOrWhiteSpace(key)) return null;
                return await api.GetEquippedBuildAsync(key, character, token);
            }
        };
        Native.MainWindowPlacement.Attach(mainWindow, DataPath("main-window.json"), log);
        var handbookTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        handbookTimer.Tick += (_, _) =>
        {
            if (_viewModel is { IsHome: true } vm &&
                mainWindow.IsVisible && mainWindow.WindowState != WindowState.Minimized)
            {
                if (vm.Home.Choosing)
                {
                    vm.Home.ObserveProfession(_mumble?.ReadProfession());
                    return;
                }
                if (!vm.Home.HasGuide) return;
                vm.Home.Handbook.RefreshDay(DateTimeOffset.UtcNow);
                if (_mumble is not null)
                {
                    vm.Home.Handbook.Observe(_mumble.Read());
                }
            }
        };
        mainWindow.Closed += (_, _) => handbookTimer.Stop();
        handbookTimer.Start();
        _viewModel.MainWindowRequested += (_, _) => ShowMainWindow(mainWindow);

        // The studio is created on first use; its data is public, so it works without an account too.
        var cosmeticsStore = new SqliteCosmeticsStore(database);
        var fashion = new FashionStudioViewModel(new CosmeticsCatalog(api, cosmeticsStore), api, cosmeticsStore, keys);
        _viewModel.FashionStudioRequested += (_, _) => ShowFashionStudio(fashion, mainWindow);
        MainWindow = mainWindow;

        _hotkey = new HotkeyService();
        _hotkey.Pressed += (_, _) => _overlay.Toggle();
        _viewModel.HotkeyError = _hotkey.TryRegister(_state.Settings.Overlay.ToggleHotkey);
        _markHotkey = new HotkeyService(HotkeyService.MarkId);
        _markHotkey.Pressed += (_, _) => _viewModel.MarkHereCommand.Execute(null);
        _viewModel.MarkHotkeyError = _markHotkey.TryRegister(_state.Settings.Overlay.MarkHotkey);
        _viewModel.MarkHotkeyChanged += (_, gesture) => _viewModel.MarkHotkeyError = _markHotkey.TryRegister(gesture);

        mainWindow.Show();
        if (showDps)
        {
            _viewModel.ShowDpsCommand.Execute(null);
        }
        else if (_state.Settings.Overlay.ShowOnStartup)
        {
            _overlay.Show();
        }

        await _acquisitions.LoadAsync();
        await _viewModel.InitializeAsync();

        // Recipes are public data: use what is cached right away, then refresh in the background.
        _ = LoadRecipesAsync(recipes, recipeData, goals);
    }

    private static string[] RecipeFolders() =>
    [
        Path.Combine(AppContext.BaseDirectory, "data", "recipes"),
        DataPath("recipes"),
    ];

    private async Task LoadRecipesAsync(RecipeCatalog catalog, RecipeDataViewModel recipeData, GoalsViewModel goals)
    {
        try
        {
            // Use what is cached right away, then refresh the official recipes in the background.
            await recipeData.RebuildBookAsync();
            goals.StatusText = "Updating recipes… The first sync may take a few minutes.";

            // The forge recipes of the selected goal are fetched in parallel; they need the official recipes
            // to know which other components to look at, so this runs again once those are complete.
            var forgeRun = recipeData.RecheckSelectedAsync();
            if (await catalog.RefreshAsync() > 0)
            {
                await recipeData.RebuildBookAsync();
                forgeRun = recipeData.RecheckSelectedAsync();
            }

            await forgeRun;
            goals.StatusText = "Recipes up to date";
            _log?.Info("Officiële recepten bijgewerkt");
        }
        catch (Gw2ApiException ex)
        {
            goals.StatusText = $"Recipe sync failed: {ex.Message} Cached recipes are still available.";
            _log?.Warning($"Recepten bijwerken mislukt: {ex.Message}");
        }
        catch (Exception ex)
        {
            goals.StatusText = $"Could not load recipes: {ex.Message}";
            _log?.Failure("Recepten laden mislukt", ex);
        }
    }

    private void ShowFashionStudio(FashionStudioViewModel viewModel, Window owner)
    {
        if (_fashionStudio is null)
        {
            _fashionStudio = new FashionStudioWindow(viewModel) { Owner = owner };
            _fashionStudio.Closed += (_, _) => _fashionStudio = null;
        }

        if (_fashionStudio.WindowState == WindowState.Minimized)
        {
            _fashionStudio.WindowState = WindowState.Normal;
        }

        _fashionStudio.Show();
        _fashionStudio.Activate();
    }

    private static void ShowMainWindow(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Show();
        window.Activate();
    }
}
