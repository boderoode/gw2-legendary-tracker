using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using Gw2LegendaryTracker.Infrastructure.Combat;
using Microsoft.Win32;

namespace Gw2LegendaryTracker.App.Views;

public partial class CombatArchiveWindow
{
    internal Func<LiveCombat> ReadLive { get; init; } = () => new("None", "Overlay closed", null, false);
    private TyriaCombatApi? _api;
    private readonly Services.CombatMonitor _monitor;
    private bool _closed;

    protected override async void OnClosed(EventArgs e)
    {
        _closed = true;
        _previousSearch?.Cancel();
        _monitor.Changed -= MonitorChanged;
        base.OnClosed(e);
        if (_api is not null) await _api.DisposeAsync();
    }

    private void ToggleSources(object sender, RoutedEventArgs e) =>
        Sources.Visibility = Sources.IsVisible ? Visibility.Collapsed : Visibility.Visible;

    private void Setup(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://raidcore.gg/gw2/guides/tools/nexus/installation") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception) { Error("Unable to open the Nexus installation guide."); }
    }

    private async void FetchReport(object sender, RoutedEventArgs e)
    {
        var link = ReportLink.Text.Trim();
        IsEnabled = false;
        try
        {
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var item = await Task.Run(() => _archive.FromReportAsync(client, link, timeout.Token));
            if (_closed) return;
            ReportLink.Clear();
            if (Uri.TryCreate(link, UriKind.Absolute, out var url) && url.Host == "snowcrows.com")
            {
                var benchmark = await Task.Run(() => _archive.Load(item.Id));
                if (_closed) return;
                _reference = (benchmark, benchmark.Recorder, 0, item.Id);
                _trend = null;
                RefreshHistory(_entry?.Id ?? item.Id, preserveSelection: true);
                Sources.Visibility = Visibility.Collapsed;
                Section.SelectedIndex = 5;
                ChangeSection(null, null);
                SourceStatus.Text = "Snow Crows benchmark saved as the reference for this session.";
            }
            else
            {
                SourceStatus.Text = "Report saved locally.";
                RefreshHistory(item.Id);
            }
        }
        catch (Exception ex) when (IsFileError(ex) || ex is HttpRequestException or OperationCanceledException)
        {
            SourceStatus.Text = "Check the build or report link. If the build lists multiple logs, paste one dps.report link.";
        }
        finally { IsEnabled = true; }
    }

    private async void ToggleApi(object sender, RoutedEventArgs e)
    {
        ApiToggle.IsEnabled = false;
        try
        {
            if (_api is null)
            {
                var api = new TyriaCombatApi(_archive, ReadLive);
                try { await api.StartAsync(); }
                catch { await api.DisposeAsync(); throw; }
                if (_closed) { await api.DisposeAsync(); return; }
                _api = api;
                ApiStatus.Text = api.Address + "/combat/history";
            }
            else
            {
                var previous = _api;
                _api = null;
                await previous.DisposeAsync();
                ApiStatus.Text = "Read-only   ·   Off";
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Net.Sockets.SocketException)
        {
            ApiStatus.Text = "Local API unavailable";
        }
        finally
        {
            ApiToggle.IsEnabled = true;
            CopyAccess.IsEnabled = _api is not null;
            ApiToggle.Content = _api is null ? "Start local API" : "Stop local API";
        }
    }

    private void CopyToken(object sender, RoutedEventArgs e)
    {
        if (_api is null) return;
        try
        {
            Clipboard.SetText(_api.Token);
            SourceStatus.Text = "Session token copied. Keep it private. Stopping the API revokes it.";
        }
        catch (System.Runtime.InteropServices.COMException) { SourceStatus.Text = "Clipboard busy. Try again."; }
    }

    private void ToggleWatch(object sender, RoutedEventArgs e)
    {
        if (_monitor.Active)
        {
            _monitor.Stop();
            try { _archive.WatchFolder = null; }
            catch (Exception ex) when (IsFileError(ex))
            {
                SourceStatus.Text = "Stopped for this session. Could not clear the saved folder.";
                return;
            }
            SourceStatus.Text = _monitor.Status;
            return;
        }

        var dialog = new OpenFolderDialog { Title = "Import existing and new logs from this folder and its subfolders" };
        var logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Guild Wars 2", "addons", "arcdps", "arcdps.cbtlogs");
        if (Directory.Exists(logs)) dialog.InitialDirectory = logs;
        if (dialog.ShowDialog(this) != true) return;
        SourceStatus.Text = "";
        var remember = RememberFolder.IsChecked == true;
        try { _archive.WatchFolder = remember ? dialog.FolderName : null; }
        catch (Exception ex) when (IsFileError(ex))
        {
            SourceStatus.Text = "Could not save your folder preference.";
            return;
        }
        _monitor.Start(dialog.FolderName, remember);
    }

    private void MonitorChanged(bool refresh)
    {
        Watch.Content = _monitor.Active ? "Stop watching" : "Watch folder";
        RememberFolder.Visibility = _monitor.Active ? Visibility.Collapsed : Visibility.Visible;
        if (refresh && IsEnabled) RefreshHistory(_entry?.Id, preserveSelection: true);
        WatchStatus.Text = _monitor.Status;
        WatchStatus.Visibility = _monitor.Active || _monitor.Status.StartsWith("Could not", StringComparison.Ordinal)
            ? Visibility.Visible : Visibility.Collapsed;
        FullLogs.IsEnabled = !_monitor.Active;
    }

    private void UpdateParserLabel()
    {
        FullLogs.Content = _archive.FullLogs ? "Disable full logs" : "Enable full logs";
        ParserNote.Text = _archive.FullLogs
            ? "Elite Insights active · EVTC imports include available phases, boons and casts. Local reports can contain account names."
            : "Enable to download Elite Insights CLI (4 MB, .NET 10). EVTC analysis runs locally.";
    }

    private async void ToggleParser(object sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        try
        {
            if (_archive.FullLogs) _archive.DisableFullLogs();
            else
            {
                SourceStatus.Text = "Downloading and verifying Elite Insights…";
                await _archive.EnableFullLogsAsync(CancellationToken.None);
            }
            UpdateParserLabel();
            SourceStatus.Text = "Applies to new imports. Existing reports are unchanged.";
        }
        catch (Exception ex) when (IsFileError(ex) || ex is HttpRequestException or OperationCanceledException)
        {
            SourceStatus.Text = "Could not change the local parser. " + ex.Message;
        }
        finally { IsEnabled = true; }
    }
}
