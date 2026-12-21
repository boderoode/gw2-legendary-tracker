using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gw2LegendaryTracker.App.Native;
using Gw2LegendaryTracker.App.Services;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Mumble;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.Views;

public partial class PracticeWindow
{
    private readonly HudCooldowns _cooldowns = new();
    private readonly MumbleLinkReader _gameLink = new();
    private readonly DispatcherTimer _hudTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(240) };
    private HudDigitReader? _digitReader;
    private GameProfession? _profession;
    internal Func<string, CancellationToken, Task<EquippedBuild?>>? ReadEquipped { get; init; }
    private string? _character;
    private int _profileVersion;
    private long _nextBuildRead;
    private bool _readingBuild;
    private GameLogRegion? _area;
    private HudLayout? _layout;
    private WeaponBar _weapons = WeaponBar.Unknown;
    private WeaponBar _priorWeapons = WeaponBar.Unknown;
    private WeaponBar? _lastComplete;
    private int _stableFrames;
    private bool _readingHud;
    private int _hudGeneration;
    private static readonly Brush Cooling = new SolidColorBrush(Color.FromRgb(255, 195, 106));

    private void InitHud()
    {
        HudEnabled.IsChecked = _library.AutoHud;
        WaitForRecharge.IsChecked = _library.WaitForRecharge;
        _hudTimer.Tick += ReadHud;
        Loaded += (_, _) => StartHud();
    }

    private void ToggleRecharge(object sender, RoutedEventArgs e)
    {
        _library.WaitForRecharge = WaitForRecharge.IsChecked == true;
        SaveLocal();
        Display();
    }

    private void StartHud()
    {
        if (!_library.AutoHud) { ClearHud("Off"); return; }
        _hudTimer.Start();
        ReadHud(null, EventArgs.Empty);
    }

    private void ToggleHud(object sender, RoutedEventArgs e)
    {
        _library.AutoHud = HudEnabled.IsChecked == true;
        if (_clock?.Follow == true) Pause();
        ConfigureFollow();
        SaveLocal();
        _hudGeneration++;
        _hudTimer.Stop();
        if (!_library.AutoHud)
        {
            _profession = null;
            ClearWeapons();
            ObserveKeys(null);
            _character = null;
            _profileVersion++;
            SetEquipped(null);
            PlayerLink.Visibility = Visibility.Collapsed;
        }
        StartHud();
    }

    private void SetEquipped(EquippedBuild? build)
    {
        if (_library.Equipped == null && build == null) return;
        _library.Equipped = build;
        if (_plan == null) return;
        _cooldowns.Clear();
        RenderBar();
        RenderBindings();
        UpdateHint();
        Display();
    }

    private async Task RefreshBuildAsync(string character, int version)
    {
        if (ReadEquipped == null || _readingBuild || Now < _nextBuildRead) return;
        _readingBuild = true;
        _nextBuildRead = Now + 90000;
        try
        {
            var profile = await ReadEquipped(character, _stop.Token);
            if (!_closed && version == _profileVersion)
                SetEquipped(profile?.Matches(_profession) == true && _profession?.Matches(_plan?.Guide) == true ? profile : null);
        }
        catch (Exception ex) when (ex is Core.Gw2.Gw2ApiException or System.IO.IOException or UnauthorizedAccessException
            or System.Security.Cryptography.CryptographicException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (!_closed && version == _profileVersion) SetEquipped(null);
        }
        finally { _readingBuild = false; }
    }

    private void MatchPlayer(object sender, RoutedEventArgs e)
    {
        if (_profession == null) return;
        OpenProfession(_profession);
    }

    internal void OpenProfession(GameProfession player)
    {
        if (_busy) return;
        var saved = _library.Plans.FirstOrDefault(p => player.Matches(p.Guide) == true);
        if (saved != null && player.Matches(_plan?.Guide) != true)
        {
            Select(saved);
            SaveLocal();
            return;
        }
        var trial = PracticeLibrary.Trials.FirstOrDefault(t => player.Matches(t.Guide) == true);
        if (trial == null)
        {
            if (saved != null) Select(saved);
            else
            {
                ShowPanel(Training);
                Link.Clear();
                Status.Text = $"Paste a Snow Crows {player.Name} build or a dps.report URL to start.";
            }
            return;
        }
        ShowPanel(Trials);
        _changing = true;
        Weapon.SelectedIndex = Role.SelectedIndex = 0;
        _changing = false;
        Build.ItemsSource = PracticeLibrary.Trials.Where(t => player.Matches(t.Guide) == true).ToArray();
        Build.SelectedItem = trial;
        MatchCount.Text = $"Playing {player.Name} · {Build.Items.Count} available";
    }

    private void ClearHud(string message)
    {
        _priorWeapons = _weapons = WeaponBar.Unknown;
        _lastComplete = null;
        ResetFollow();
        _stableFrames = 0;
        _highlights?.Clear();
        _candidates.Clear();
        _cooldowns.Clear();
        var hadReadings = _layout != null;
        _layout = null;
        HudStatus.Text = message;
        HudIndicator.Text = _library.AutoHud ? _profession?.Name ?? "Auto" : "Off";
        if (hadReadings) Display();
        if (_library.AutoHud && Training.Visibility == Visibility.Visible)
            _strip?.Waiting(message);
    }

    private sealed record HudScan(GameLogRegion? Area, HudLayout? Layout, Dictionary<string, string?> Values,
        Dictionary<string, string> Keys, WeaponBar Weapons);

    private readonly Dictionary<string, (string Label, int Count)> _candidates = [];

    private void ObserveKeys(Dictionary<string, string>? keys)
    {
        var changed = false;
        if (keys == null)
        {
            changed = _library.HudKeys.Count != 0;
            _library.HudKeys.Clear();
            _candidates.Clear();
        }
        else
        {
            foreach (var missing in _candidates.Keys.Except(keys.Keys).ToArray()) _candidates.Remove(missing);
            foreach (var (slot, label) in keys)
            {
                var previous = _candidates.GetValueOrDefault(slot);
                var count = previous.Label == label ? Math.Min(3, previous.Count + 1) : 1;
                _candidates[slot] = (label, count);
                if (count < 3 || _library.HudKeys.GetValueOrDefault(slot) == label) continue;
                _library.HudKeys[slot] = label;
                changed = true;
            }
        }
        if (!changed || _plan == null) return;
        RenderBar();
        RenderProfession();
        RenderBindings();
        UpdateHint();
        Display();
    }

    private static HudScan Scan(GameProfession? profession, HudDigitReader reader, double? previousPitch, GameLogRegion? previous,
        WeaponLoadout? equipment)
    {
        // CanRead revalidates the foreground window, PID and bounds without enumerating processes.
        var client = previous?.CanRead() == true ? previous : GameLogRegion.Find();
        if (client == null || (profession?.ProcessId > 0 && profession.ProcessId != client.ProcessId))
            return new(null, null, [], [], WeaponBar.Unknown);
        // The HUD is centered in client pixels. Infer spacing from the actual dividers, not the monitor resolution.
        // After acquisition leave some margin for a scale change. Losing the bar restores full search.
        var width = Math.Min(1600, client.Client.Width);
        var height = Math.Min(360, client.Client.Height);
        if (previousPitch is double pitch)
        {
            width = Math.Min(width, Math.Max(400, 2 * (int)Math.Ceiling(6.6 * pitch)));
            height = Math.Min(height, (int)Math.Ceiling(2.8 * pitch));
        }
        var area = client with { Crop = new Int32Rect((client.Client.Width - width) / 2, client.Client.Height - height, width, height) };
        if (area.Capture() is not { } frame) return new(null, null, [], [], WeaponBar.Unknown);
        var gray = new FormatConvertedBitmap(frame, PixelFormats.Gray8, null, 0);
        var pixels = new byte[width * height];
        gray.CopyPixels(pixels, width, 0);
        var layout = HudLayout.Find(pixels, width, height, profession?.SlotLimit ?? 7);
        Dictionary<string, string?> readings = [];
        Dictionary<string, string> keys = [];
        var matches = new List<WeaponMatch>();
        if (layout != null)
        {
            var rgb = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var buffer = new byte[HudKeyLabels.Width * 4 * HudKeyLabels.Height];
            var size = layout.Icons[0].Size;
            var pixelsPerSkill = new byte[size * size * 4];
            foreach (var icon in layout.Icons)
            {
                readings[icon.Slot] = reader.Read(new CroppedBitmap(frame, new Int32Rect(icon.X, icon.Y, icon.Size, icon.Size)));
                if (profession != null && icon.Slot is "1" or "2" or "3" or "4" or "5")
                {
                    rgb.CopyPixels(new Int32Rect(icon.X, icon.Y, size, size), pixelsPerSkill, size * 4, 0);
                    var match = WeaponIndex.Identify(profession.Profession, icon.Slot[0] - '0', pixelsPerSkill,
                        size, readings[icon.Slot] != null);
                    if (match != null) matches.Add(match);
                }
                var small = icon.Slot.StartsWith('F');
                if (small ? icon.Size is < 32 or > 36 : icon.Size is < 49 or > 54) continue;
                var x = icon.X + icon.Size / 2 - HudKeyLabels.Width / 2;
                var y = icon.Y + icon.Size / 2 + (small ? 8 : 18) - 2;
                if (x < 0 || y < 0 || x + HudKeyLabels.Width > width || y + HudKeyLabels.Height > height) continue;
                rgb.CopyPixels(new Int32Rect(x, y, HudKeyLabels.Width, HudKeyLabels.Height), buffer, HudKeyLabels.Width * 4, 0);
                if (HudKeyLabels.Read(buffer) is { } label) keys[icon.Slot] = label;
            }
        }
        return new(area, layout, readings, keys, WeaponBar.Resolve(matches, equipment));
    }

    private async void ReadHud(object? sender, EventArgs e)
    {
        if (_closed || _readingHud || !_library.AutoHud) return;
        var generation = _hudGeneration;
        _readingHud = true;
        try
        {
            var profession = _gameLink.ReadProfession();
            if (profession == null && _profession != null && _applied != null)
            {
                // GW2 can stop updating MumbleLink when minimized. Keep the exercise but
                // never use stale positions or keys for live observation.
                _hudTimer.Interval = TimeSpan.FromMilliseconds(950);
                ClearHud("Waiting for GW2. Showing the last known weapons.");
                WeaponSummary.Text = $"Last known weapons · {_applied.Label}";
                return;
            }
            var character = profession == null ? null : _gameLink.CurrentCharacter();
            if (_character != character || _profession?.ProfessionId != profession?.ProfessionId ||
                _profession?.SpecializationId != profession?.SpecializationId || _profession?.ProcessId != profession?.ProcessId)
            {
                _character = character;
                ClearWeapons();
                ObserveKeys(null);
                _profileVersion++;
                _nextBuildRead = 0;
                SetEquipped(null);
                PlayerLink.Visibility = profession != null && (PracticeLibrary.Trials.Any(t => profession.Matches(t.Guide) == true) ||
                    _library.Plans.Any(p => profession.Matches(p.Guide) == true)) ? Visibility.Visible : Visibility.Collapsed;
                PlayerLink.Content = $"My {profession?.Name}";
                if (_plan == null && profession != null && Trials.IsVisible && !Link.IsKeyboardFocusWithin &&
                    Build.Items.OfType<BuildTrial>().FirstOrDefault(t => profession.Matches(t.Guide) == true) is { } trial)
                    Build.SelectedItem = trial;
            }
            if (_profession != profession)
            {
                _profession = profession;
                ApplyWeapons();
                ClearHud("Detecting skill bar…");
            }
            var inactive = Training.Visibility != Visibility.Visible || _plan == null || _busy ||
                profession?.MapOpen == true || profession?.Mounted == true ||
                profession?.Matches(_plan?.Guide) == false || _plan?.Source == "Manual";
            _hudTimer.Interval = TimeSpan.FromMilliseconds(inactive ? 500 : _clock?.Playing == true ? 80 : 240);
            if (Training.Visibility != Visibility.Visible || _plan == null || _busy)
            {
                ClearHud("Waiting for practice.");
                return;
            }
            if (profession?.MapOpen == true) { ClearHud("Paused while the world map is open."); return; }
            if (profession?.Mounted == true) { ClearHud("Skill highlights resume when you dismount."); return; }
            if (profession?.Matches(_plan.Guide) == false)
            {
                ClearHud($"You are playing {profession.Name}. This guide uses another specialization. Timed practice is available.");
                HudIndicator.Text = $"{profession.Name} · different build";
                return;
            }
            if (_plan.Source == "Manual") { ClearHud("Manual steps have no game slot IDs."); return; }
            if (!string.IsNullOrWhiteSpace(character))
            {
                _ = RefreshWeaponsAsync(character, _profileVersion);
                if (profession?.Matches(_plan.Guide) == true) _ = RefreshBuildAsync(character, _profileVersion);
            }
            _digitReader ??= new HudDigitReader();
            var now = Now;
            var plan = _plan;
            var pitch = _layout?.Pitch;
            var previousArea = _area;
            var equipment = _equipment;
            var scan = await Task.Run(() => Scan(profession, _digitReader, pitch, previousArea, equipment));
            if (_closed || generation != _hudGeneration || !ReferenceEquals(plan, _plan) ||
                Training.Visibility != Visibility.Visible || _busy) return;
            if (scan.Area == null || !scan.Area.CanRead() || Now - now > HudCooldowns.LifetimeMs)
            {
                _hudTimer.Interval = TimeSpan.FromMilliseconds(950);
                ClearHud("Waiting for GW2 in the foreground.");
                return;
            }
            if (scan.Layout == null)
            {
                ClearHud("Looking for the skill bar. Keep the icons visible.");
                return;
            }
            if (_area?.Window != scan.Area.Window || _area.Client != scan.Area.Client ||
                _layout == null || Math.Abs(_layout.Pitch - scan.Layout.Pitch) > 1)
            {
                _cooldowns.Clear();
                _stableFrames = 0;
                _priorWeapons = _weapons = WeaponBar.Unknown;
                _lastComplete = null;
                ResetFollow();
                _candidates.Clear();
            }
            _layout = _area?.Window == scan.Area.Window && _area.Client == scan.Area.Client && _area.Crop == scan.Area.Crop
                ? scan.Layout.Stabilize(_layout) : scan.Layout;
            _area = scan.Area;
            if (_stableFrames == 0) ShowWeapons();
            _stableFrames = Math.Min(3, _stableFrames + 1);
            var detected = scan.Weapons.ConfirmWith(_priorWeapons);
            _priorWeapons = scan.Weapons;
            var changed = detected != _weapons;
            var previous = _lastComplete;
            if (changed)
            {
                _weapons = detected;
                ObserveLandWeapons(detected);
                if (detected.Main != null && detected.Off != null) _lastComplete = detected;
                _cooldowns.Clear();
                _signals.Clear();
                _waitingSince = Now;
            }
            ObserveKeys(scan.Keys);
            var values = new List<string>();
            foreach (var (slot, digits) in scan.Values)
            {
                _cooldowns.Observe(slot, digits, now);
                if (_cooldowns.Get(slot, now) is decimal seconds) values.Add($"{slot} · {seconds:0.#}s");
            }
            HudIndicator.Text = $"{profession?.Name ?? "GW2"} · {_weapons.Label}";
            HudStatus.Text = $"{scan.Values.Count} slots · " + (_library.HudKeys.Count > 0 ? $"{_library.HudKeys.Count} key labels · " : "") +
                (values.Count == 0 ? "No confirmed digits. A dash means unknown." : string.Join("   ", values));
            if (changed && previous != null && _clock is { Playing: true } clock &&
                (clock.Follow || Paced.IsChecked == true) &&
                _weapons.Completes(previous, _steps[_clock.Index]))
            {
                if (clock.Follow) AdvancePractice("Bar change");
                else clock.Advance(Now);
            }
            else ReadSignals(scan, now);
            Display();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception or System.IO.IOException)
        {
            if (!_closed && generation == _hudGeneration) ClearHud("Waiting for the GW2 interface.");
        }
        finally { _readingHud = false; }
    }

    private void ShowHighlights(PracticeStep current, PracticeStep? next, decimal? cd, decimal? nextCd)
    {
        if (_highlights == null) return;
        if (_closed || _busy || _stableFrames < 3 || _clock?.Finished != false || _plan == null || _layout == null ||
            _area == null || Training.Visibility != Visibility.Visible || !_library.AutoHud)
        {
            _highlights.Clear();
            if (_library.AutoHud && _layout == null && Training.Visibility == Visibility.Visible)
                _strip?.Waiting(HudStatus.Text);
            return;
        }
        if (WeaponHint(current) != null) { _highlights.Clear(); return; }
        _highlights.Present(_area, _library.Highlight(_plan, _layout, current, cd),
            WeaponHint(next) == null ? _library.Highlight(_plan, _layout, next, nextCd) : null);
    }

    private string? WeaponHint(PracticeStep? step) =>
        step == null || _layout == null || _plan?.Source == "Manual" ? null : _weapons.Requirement(step);

    private decimal? LiveCooldown(PracticeStep? step)
    {
        if (step == null || _plan == null || _layout == null) return null;
        if (WeaponHint(step) != null) return null;
        if (_library.UtilityConflict(_plan, _library.UtilityIndex(_plan, step))) return null;
        var slot = _library.HudSlot(_plan, step);
        return _layout.Icons.Any(i => i.Slot == slot) ? _cooldowns.Get(slot, Now) : null;
    }
}
