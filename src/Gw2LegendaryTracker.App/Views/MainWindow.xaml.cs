using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using Microsoft.Win32;
using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Infrastructure.Persistence;

namespace Gw2LegendaryTracker.App.Views;

public partial class MainWindow : Window
{
    internal MainWindow(Services.CombatMonitor monitor)
    {
        InitializeComponent();
        _combatMonitor = monitor;
        Dashboard.ImportRequested += (_, _) =>
        {
            ViewModel.OpenTrackerCommand.Execute(MainTabs.Masteries);
            OnImportPlanFileClick(this, new RoutedEventArgs());
        };
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is AppViewModel viewModel)
            {
                viewModel.Goals.AddSourceRequested += OnAddSourceRequested;
                viewModel.Masteries.ClipboardRequested += OnClipboardRequested;
                viewModel.Collections.ClipboardRequested += OnClipboardRequested;
            }
        };
    }

    private AppViewModel ViewModel => (AppViewModel)DataContext;

    private CombatArchiveWindow? _archive;
    private PracticeWindow? _practice;
    internal Func<string, CancellationToken, Task<Core.Combat.EquippedBuild?>>? ReadEquipped { get; init; }
    internal Func<string, CancellationToken, Task<Core.Combat.WeaponLoadout?>>? ReadWeapons { get; init; }

    internal PracticeWindow OpenPractice()
    {
        if (_practice == null)
        {
            _practice = new PracticeWindow { Owner = this, ReadEquipped = ReadEquipped, ReadWeapons = ReadWeapons, Dps = ViewModel.Dps };
            _practice.Closed += (_, _) => _practice = null;
            _practice.Show();
        }
        if (_practice.WindowState == WindowState.Minimized) _practice.WindowState = WindowState.Normal;
        _practice.Activate();
        return _practice;
    }
    private readonly Services.CombatMonitor _combatMonitor;

    private void OpenArchive(object sender, RoutedEventArgs e)
    {
        if (_archive is null)
        {
            var meter = ViewModel.Dps;
            _archive = new CombatArchiveWindow(_combatMonitor) { Owner = this, ReadLive = () => meter.Snapshot };
            _archive.Closed += (_, _) => _archive = null;
            _archive.Show();
        }

        if (_archive.WindowState == WindowState.Minimized) _archive.WindowState = WindowState.Normal;
        _archive.Activate();
    }

    // Wide windows scroll the two panes independently. Narrow windows share a single vertical scroll.
    private void OnWorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var viewport = (ScrollViewer)sender;
        var grid = (Grid)viewport.Content;
        var stacked = e.NewSize.Width < 875;
        viewport.VerticalScrollBarVisibility = stacked ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        grid.ColumnDefinitions[0].Width = stacked ? new GridLength(1, GridUnitType.Star)
            : new GridLength(Math.Clamp(e.NewSize.Width * 0.37, 350, 425));
        grid.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(grid.Children[1], stacked ? 0 : 1);
        Grid.SetRow(grid.Children[1], stacked ? 1 : 0);
        foreach (ScrollViewer pane in grid.Children)
        {
            pane.MaxHeight = stacked ? double.PositiveInfinity : Math.Max(0, e.NewSize.Height - grid.Margin.Top);
            pane.VerticalScrollBarVisibility = stacked ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        }
    }

    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var narrow = e.NewSize.Width < 900;
        System.Windows.Controls.Grid.SetRow(HeaderActions, narrow ? 1 : 0);
        HeaderActions.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        HeaderActions.Margin = new Thickness(0, narrow ? 8 : 0, 0, 0);
        StatusLabel.MaxWidth = Math.Clamp(e.NewSize.Width - 222, 90, 230);
    }

    // PasswordBox cannot be data-bound on purpose: the key is read once, passed on, and the box is cleared.
    private async void OnConnectClick(object sender, RoutedEventArgs e) => await ConnectAsync();

    private async void OnApiKeyBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await ConnectAsync();
        }
    }

    private async Task ConnectAsync()
    {
        var input = ApiKeyBox.Password;
        await ViewModel.ConnectAsync(input);
        if (ViewModel.HasApiKey)
        {
            ApiKeyBox.Clear();
        }
    }

    private async void OnForgeConnectClick(object sender, RoutedEventArgs e) => await ConnectForgeAsync();

    private async void OnForgeKeyBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await ConnectForgeAsync();
        }
    }

    private async Task ConnectForgeAsync()
    {
        await ViewModel.RecipeData.ConnectAsync(ForgeKeyBox.Password);
        if (ViewModel.RecipeData.HasKey)
        {
            ForgeKeyBox.Clear();
        }
    }

    private async void OnForgeDisconnectClick(object sender, RoutedEventArgs e) => await ViewModel.RecipeData.DisconnectAsync();

    private async void OnDisconnectClick(object sender, RoutedEventArgs e) => await ViewModel.DisconnectAsync();

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Gegevens exporteren",
            Filter = "Export van GW2 Legendary Tracker (*.json)|*.json",
            FileName = $"gw2-legendary-tracker-{DateTime.Now:yyyyMMdd}.json",
            AddExtension = true,
            DefaultExt = ".json",
        };

        if (dialog.ShowDialog(this) == true)
        {
            await ViewModel.DataTransfer.ExportAsync(dialog.FileName);
        }
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Gegevens importeren",
            Filter = "Export van GW2 Legendary Tracker (*.json)|*.json",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var answer = MessageBox.Show(
            this,
            "Dit vervangt je huidige Legendaries, afvinkingen, notities en instellingen door de inhoud van het bestand, en ook je masteryplan als het bestand er een bevat.\n\nEr wordt eerst automatisch een back-up gemaakt. Doorgaan?",
            "Importeren",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (answer == MessageBoxResult.Yes)
        {
            await ViewModel.DataTransfer.ImportAsync(dialog.FileName);
        }
    }

    private void OnClipboardRequested(object? sender, ClipboardRequest request)
    {
        // The main window lives as long as the app (also when hidden), so it serves the overlay's requests too.
        // The requester tells the user where it fits: the tab's message strip or the overlay's footer.
        string? error = null;
        try
        {
            Clipboard.SetText(request.Text);
        }
        catch (ExternalException ex)
        {
            // Another program can hold the clipboard for a moment.
            error = ex.Message;
        }

        request.Completed(error);
    }

    private async void OnPastePlanClick(object sender, RoutedEventArgs e)
    {
        string text;
        try
        {
            text = Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
        }
        catch (ExternalException ex)
        {
            ViewModel.Masteries.Report(true, $"Het klembord kon niet worden gelezen. Probeer het nog eens. ({ex.Message})");
            return;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            ViewModel.Masteries.Report(true, "Er staat geen tekst op het klembord. Kopieer eerst het antwoord van de AI.");
            return;
        }

        await ImportPlanTextAsync(text);
    }

    private async void OnImportPlanFileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import mastery plan",
            Filter = "Mastery plan (*.json;*.txt;*.md)|*.json;*.txt;*.md|All files (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var read = await UserDataFiles.ReadAsync(dialog.FileName);
        if (read.Text is null)
        {
            ViewModel.Masteries.Report(true, read.Error ?? "Could not read the file.");
            return;
        }

        await ImportPlanTextAsync(read.Text);
    }

    /// <summary>Records a key combination for "markeer hier". Modifier keys alone wait for the real key; Tab leaves the field.</summary>
    private void OnMarkHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab or Key.Escape)
        {
            return;
        }

        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        var modifiers = HotkeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            modifiers |= HotkeyModifiers.Control;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= HotkeyModifiers.Alt;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }

        ViewModel.SetMarkHotkey(new HotkeyGesture(modifiers, KeyInterop.VirtualKeyFromKey(key)));
    }

    private void OnStartRouteHere(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RouteStopRow row }) return;
        ViewModel.Collections.StartAt(row);
        WorldPathToggle.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
        OnShowWorldPath(sender, e);
    }

    private void OnShowWorldPath(object sender, RoutedEventArgs e)
    {
        ViewModel.IsCollectionMode = true;
        if (!ViewModel.IsOverlayVisible) ViewModel.ToggleOverlayCommand.Execute(null);
    }

    private async void OnImportPackClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Marker pack importeren",
            Filter = "Marker pack (*.taco;*.zip)|*.taco;*.zip|All files (*.*)|*.*",
            CheckFileExists = true,
        };

        // Packs downloaded with Blish HUD live here; start there when it exists.
        var blish = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Guild Wars 2", "addons", "blishhud", "markers");
        if (Directory.Exists(blish))
        {
            dialog.InitialDirectory = blish;
        }

        if (dialog.ShowDialog(this) == true)
        {
            await ViewModel.Collections.ImportPackAsync(dialog.FileName);
        }
    }

    private async Task ImportPlanTextAsync(string text)
    {
        var masteries = ViewModel.Masteries;
        var preview = masteries.PreviewImport(text);
        if (!preview.Succeeded)
        {
            return;
        }

        var confirm = new MasteryImportPreviewWindow(preview, replacesPlan: masteries.HasPlan) { Owner = this };
        if (confirm.ShowDialog() == true)
        {
            await masteries.ApplyImportAsync(preview);
        }
    }

    private async void OnExportPlanClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Masteryplan exporteren",
            Filter = "Mastery plan (*.json)|*.json",
            FileName = $"gw2-mastery-plan-{DateTime.Now:yyyyMMdd}.json",
            AddExtension = true,
            DefaultExt = ".json",
        };

        if (dialog.ShowDialog(this) == true)
        {
            await ViewModel.Masteries.ExportAsync(dialog.FileName);
        }
    }

    private void OnAddSourceRequested(object? sender, UnbuyableRowVm row)
    {
        var editor = ViewModel.Acquisitions.CreateEditor(row.ItemId, row.Name);
        new OfferEditorWindow(editor) { Owner = this }.ShowDialog();
    }

    private void OnOpenCustomDataFolderClick(object sender, RoutedEventArgs e) => OpenFolder(ViewModel.Acquisitions.CustomDataFolder);

    private void OnOpenLogFolderClick(object sender, RoutedEventArgs e) => OpenFolder(ViewModel.DataTransfer.LogFolder);

    private void OnOpenBackupFolderClick(object sender, RoutedEventArgs e) => OpenFolder(ViewModel.DataTransfer.BackupFolder);

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void OnLinkNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
