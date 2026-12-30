using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gw2LegendaryTracker.App.Services;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.Views;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The WPF window releases the cancellation source and shortcut in OnClosed.")]
public partial class PracticeWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly CancellationTokenSource _stop = new();
    private PracticeLibrary _library = new();
    private PracticePlan? _plan;
    private PracticeStep[] _steps = [];
    private PracticeClock? _clock;
    private PracticeStrip? _strip;
    private bool _stripDismissed;
    private SkillHighlights? _highlights;
    private HotkeyService? _shortcut;
    private bool _changing;
    private bool _closed;
    private bool _readOnly;
    private bool _busy;
    private static long Now => Environment.TickCount64;

    internal PracticeWindow()
    {
        InitializeComponent();
        _timer.Tick += Tick;
        _save.Tick += (_, _) => SaveLocal();
        foreach (var box in new[] { Timing, Movement, Recovery, Again }) box.ItemsSource = new[] { "—", "1", "2", "3", "4", "5" };
        Lines.Text = "1 | First hit | 800\n3 | Follow-up | 1200";
        Link.Text = PracticeLibrary.Trials[0].Guide;
        try { _library = PracticeLibrary.Load(); }
        catch (Exception ex) when (FileError(ex))
        {
            _readOnly = true;
            Status.Text = "Could not read the practice library. Changes will stay in memory.";
        }
        InitHud();
        Loaded += (_, _) => OfferOverlay();
        _changing = true;
        Weapon.ItemsSource = PracticeLibrary.Trials.SelectMany(b => b.Weapons).Distinct().Order().Prepend("Any weapon").ToArray();
        Role.ItemsSource = PracticeLibrary.Trials.Select(b => b.Role).Distinct().Order().Prepend("Any role").ToArray();
        Weapon.SelectedItem = _library.PreferredWeapon ?? "Any weapon";
        Role.SelectedItem = _library.PreferredRole ?? "Any role";
        _changing = false;
        RefreshTrials();
        var plan = _library.Plans.FirstOrDefault(x => x.Title == _library.LastPlan) ?? _library.Plans.FirstOrDefault();
        if (plan != null) Select(plan);
        else ShowPanel(Trials);
    }

    private static bool FileError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException;

    private void SaveLocal()
    {
        _save.Stop();
        if (_readOnly) { Status.Text = "Practice library unavailable. Changes are temporary."; return; }
        try { _library.Save(); }
        catch (Exception ex) when (FileError(ex)) { Status.Text = "Could not save your practice preferences."; }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        Dps?.FollowPractice(false);
        _hudTimer.Stop();
        _gameLink.Dispose();
        _timer.Stop();
        _stop.Cancel();
        _stop.Dispose();
        _strip?.Close();
        if (_save.IsEnabled) SaveLocal();
        base.OnClosed(e);
    }

    private void ShowPanel(FrameworkElement panel)
    {
        _hudGeneration++;
        ClearHud(_library.AutoHud ? "Waiting for GW2." : "Off");
        Pause();
        foreach (var element in new FrameworkElement[] { Training, Manual, Trials })
            element.Visibility = element == panel ? Visibility.Visible : Visibility.Collapsed;
        TrialsButton.Content = panel == Trials ? "Back to practice" : "Compare builds";
        EditButton.Content = panel == Manual ? "Back to practice" : "Manual steps";
        if (panel == Trials) ChooseTrial(null, null);
    }

    private void ToggleTrials(object sender, RoutedEventArgs e) => ShowPanel(Trials.IsVisible ? Training : Trials);

    private void ToggleManual(object sender, RoutedEventArgs e)
    {
        if (Manual.IsVisible) { ShowPanel(Training); return; }
        if (_plan?.Source == "Manual")
        {
            ManualTitle.Text = _plan.Title;
            Lines.Text = string.Join("\n", _plan.Steps.Select((s, i) =>
                $"{_plan.Key(s)} | {s.Name} | {(i == _plan.Steps.Length - 1 ? _plan.LastDelayMs : _plan.Steps[i + 1].TimeMs - s.TimeMs)}"));
        }
        ShowPanel(Manual);
    }

    private void SaveManual(object sender, RoutedEventArgs e)
    {
        var title = ManualTitle.Text.Trim();
        if (title.Length == 0 || _library.Plans.Any(p => p.Title == title && p.Source != "Manual"))
        { Status.Text = "Choose a name distinct from imported plans."; return; }
        try { Add(PracticePlan.Manual(title, Lines.Text)); }
        catch (InvalidDataException ex) { Status.Text = ex.Message; }
    }

    private void ImportLink(object sender, RoutedEventArgs e) => _ = ImportAsync(null, 0, 0, null);

    internal async Task ImportAsync(FightReport? fight, int player, int phase, string? id)
    {
        if (_busy || _closed) return;
        _busy = true;
        Pause();
        IsEnabled = false;
        var link = Link.Text.Trim();
        Status.Text = "Reading benchmark and public skill slots…";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            if (fight == null)
            {
                var store = CombatArchive.Local();
                var plans = await Task.Run(() => GuidePractice.ImportAsync(store, client, link, timeout.Token));
                if (_closed) return;
                foreach (var item in plans.Reverse()) _library.Add(item);
                Select(plans[0]);
                SaveLocal();
                return;
            }
            var plan = fight.Practice(player, phase) with { ReportId = id };
            plan = plan with { Title = $"{plan.Title} · {player + 1} · {id?[..Math.Min(6, id.Length)]}" };
            try { plan = await PracticeLibrary.WithSlotsAsync(plan, client, timeout.Token); }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
            {
                if (_closed) return;
            }
            if (!_closed) Add(plan);
        }
        catch (Exception ex) when (FileError(ex) || ex is HttpRequestException or OperationCanceledException)
        {
            Status.Text = ex is InvalidDataException ? ex.Message : "Import failed. Check the URL or try a direct dps.report link. Manual steps work offline.";
        }
        finally { _busy = false; IsEnabled = true; }
    }

    private void Add(PracticePlan plan)
    {
        _library.Add(plan);
        Select(plan);
        SaveLocal();
    }

    private void ChoosePlan(object sender, SelectionChangedEventArgs e)
    {
        if (_changing || Saved.SelectedItem is not PracticePlan plan) return;
        Select(plan);
        SaveLocal();
    }

    private void Select(PracticePlan plan)
    {
        ShowPanel(Training);
        if (_profession?.Matches(plan.Guide) != true) _library.Equipped = null;
        _plan = plan;
        _library.LastPlan = plan.Title;
        _changing = true;
        Saved.ItemsSource = _library.Plans.ToArray();
        Saved.SelectedItem = plan;
        if (plan.Guide != null) Link.Text = plan.Guide;
        _changing = false;
        Autos.IsChecked = plan.Source.StartsWith("Guide", StringComparison.Ordinal) || plan.Steps.All(s => s.Auto);
        Repeat.IsChecked = plan.Source == "Guide loop";
        ProfessionPanel.IsExpanded = plan.Morphs.Length == 3 || plan.Steps.Any(s => PracticeLibrary.MorphNames.ContainsKey(s.Id));
        ResetSteps();
        Status.Text = plan.Source == "Manual" ? "Manual sequence · Timed practice only" :
            plan.Source.StartsWith("Guide", StringComparison.Ordinal) ? "Guide order · 1 s per step at 100%. Check conditional steps in the guide. Select other sections above." :
            $"Recorded casts · {plan.Source} · Review suggested keys. Timing does not follow your live casts.";
        _previousStatus = _clock?.Follow == true ? Status.Text : null;
        FollowHint();
        if (IsLoaded) OfferOverlay();
    }

    private void ResetSteps(bool preserve = false)
    {
        if (_plan == null) return;
        var old = preserve ? _clock : null;
        var wasPlaying = old?.Playing == true;
        var before = _sourceIndices;
        Pause();
        _clock = null;
        _applied = CurrentWeapons();
        var baseSteps = _plan.Steps.Where(s => Autos.IsChecked == true || !s.Auto).ToArray();
        if (baseSteps.Length == 0) { Autos.IsChecked = true; baseSteps = _plan.Steps; }
        var adapted = _applied?.Filter(baseSteps, _profession?.Profession);
        _steps = adapted?.Steps ?? baseSteps;
        if (_plan.Source != "Manual")
            _steps = _steps.Select(s => WeaponIndex.Lookup(s.Id) is { } skill ? s with
            {
                Slot = $"Weapon_{skill.Slot}",
                Name = s.Name.StartsWith("Skill #", StringComparison.Ordinal) ? skill.Name : s.Name
            } : s).ToArray();
        _sourceIndices = adapted?.SourceIndices ?? Enumerable.Range(0, baseSteps.Length).ToArray();
        ShowWeapons();
        _changing = true;
        Sequence.ItemsSource = _steps.Select((s, i) => new { Number = i + 1, s.Name, Time = $"{s.TimeMs / 1000d:0.00}s" }).ToArray();
        RenderBar();
        RenderProfession();
        RenderBindings();
        _changing = false;
        Transport.IsEnabled = _steps.Length != 0;
        UpdateHint();
        if (_steps.Length == 0)
        {
            _highlights?.Clear();
            _strip?.ShowCue("—", "No matching skills", "—", false);
            Current.Text = "Choose a guide for your equipped weapons";
            NowKey.Text = NextKey.Text = "—";
            Upcoming.Text = Counter.Text = RangeLabel.Text = "";
            LessonPanel.IsExpanded = false;
            return;
        }
        var first = 0;
        var last = _steps.Length - 1;
        if (old != null && (old.First > 0 || old.Last < before.Length - 1))
        {
            var start = Array.FindIndex(_sourceIndices, i => i >= before[old.First]);
            var end = Array.FindLastIndex(_sourceIndices, i => i <= before[old.Last]);
            if (start >= 0 && end >= start) (first, last) = (start, end);
        }
        Range(first, last);
        if (old == null || _clock == null) return;
        var position = Array.FindIndex(_sourceIndices, i => i >= before[old.Index]);
        _clock.Seek(position < 0 ? last : position, Now);
        if (wasPlaying) PlayPause(this, EventArgs.Empty);
        else Display();
    }

    private void UpdateHint()
    {
        if (_plan == null) return;
        var count = _steps.DistinctBy(s => s.Id).Count(s => string.IsNullOrWhiteSpace(_library.Key(_plan, s)));
        var source = _library.HudKeys.Count > 0 && _plan.Source != "Manual"
            ? $"{_library.HudKeys.Count} labels read from GW2. Personal keys take priority."
            : _library.AutoHud && _plan.Source != "Manual"
                ? "Return to GW2 to detect supported key labels." : "Edits save locally.";
        KeyHint.Text = Enumerable.Range(0, 3).Any(i => _library.UtilityConflict(_plan, i))
            ? "Utility mismatch with last GW2 build. Check the marked slots."
            : count == 0 ? source : $"{count} unassigned (?). {source}";
    }

    private void BindingChanged(object sender, TextChangedEventArgs e)
    {
        if (_changing || _plan == null || sender is not TextBox { IsKeyboardFocusWithin: true, Tag: int id } box) return;
        _plan.Bindings[id] = box.Text.Trim();
        if (id > 0 && _plan.Guide != null)
            foreach (var other in _library.Plans.Where(p => p.Guide == _plan.Guide))
                other.Bindings[id] = box.Text.Trim();
        UpdateHint();
        Display();
        _save.Stop();
        _save.Start();
    }

    private void FilterAutos(object sender, RoutedEventArgs e) => ResetSteps();
    private void ChangePacing(object sender, RoutedEventArgs e) => ResetSteps(preserve: true);
    private void SetRepeat(object sender, RoutedEventArgs e) { if (_clock != null) _clock.Loop = Repeat.IsChecked == true; Display(); }
    private void ChangeSpeed(object sender, SelectionChangedEventArgs e) => _clock?.SetSpeed((Speed.SelectedIndex + 1) * 0.25, Now);
    private void AllSteps(object sender, RoutedEventArgs e) => Range(0, _steps.Length - 1);
    private void StartHere(object sender, RoutedEventArgs e) => Range(Sequence.SelectedIndex, _clock?.Last ?? 0);
    private void EndHere(object sender, RoutedEventArgs e) => Range(_clock?.First ?? 0, Sequence.SelectedIndex);

    private void Range(int first, int last)
    {
        if (_plan == null || first < 0 || last < first || last >= _steps.Length) return;
        Pause();
        _clock = new PracticeClock(_steps, first, last, _plan.LastDelayMs,
            paced: Paced.IsChecked == true && _plan.Source != "Manual") { Loop = Repeat.IsChecked == true };
        ConfigureFollow();
        _clock.SetSpeed((Speed.SelectedIndex + 1) * 0.25, Now);
        RangeLabel.Text = $"Steps {first + 1}–{last + 1}";
        Display();
    }

    private void Seek(object sender, SelectionChangedEventArgs e)
    {
        if (_changing || _clock == null || Sequence.SelectedIndex < 0) return;
        var index = Sequence.SelectedIndex;
        Pause();
        if (index < _clock.First || index > _clock.Last) Range(0, _steps.Length - 1);
        _clock.Seek(index, Now);
        Display();
    }

    private void Restart(object sender, RoutedEventArgs e)
    {
        if (_clock == null) return;
        _clock.Seek(_clock.First, Now);
        ResetFollow();
        Display();
    }

    private void StepOnce(object sender, RoutedEventArgs e)
    {
        if (_clock?.Follow == true) { AdvancePractice("Manual"); return; }
        Pause();
        if (_clock?.Next is int next) _clock.Seek(next, Now);
        Display();
    }

    private void Pause()
    {
        _timer.Stop();
        _clock?.Pause(Now);
        Display();
    }

    private void PlayPause(object? sender, EventArgs e)
    {
        if (_clock == null || _busy || Training.Visibility != Visibility.Visible) return;
        if (_clock.Playing) Pause();
        else
        {
            _clock.Play(Now);
            ResetFollow();
            if (!_clock.Follow) _timer.Start();
            Display();
            if (_hudTimer.IsEnabled) ReadHud(null, EventArgs.Empty);
        }
        // Equipment refreshes can resume playback internally without a user action.
        if (_strip != null && !ReferenceEquals(sender, this))
            PracticeNotice.Notify(_clock.Playing ? PracticeStatus.Playing : PracticeStatus.Paused);
    }

    private void Tick(object? sender, EventArgs e)
    {
        if (_clock == null) return;
        var old = _clock.Index;
        var waiting = _clock.WaitingForRecharge;
        _clock.Tick(Now);
        if (!_clock.Playing) _timer.Stop();
        if (!_clock.Playing || old != _clock.Index || waiting != _clock.WaitingForRecharge) Display();
    }

    private void Display()
    {
        if (_plan == null || _clock == null) return;
        Dps?.FollowPractice(!_closed && _clock.Follow && _clock.Playing);
        var index = _clock.Index;
        var current = _steps[index];
        if (LessonPanel.IsExpanded) ShowLesson(current);
        var next = _clock.Next is int n ? _steps[n] : null;
        var cd = LiveCooldown(current);
        var nextCd = LiveCooldown(next);
        string Key(PracticeStep step) => _library.Key(_plan, step) is { Length: > 0 } key ? key :
            step.Slot == "Swap" ? "Swap" : "Set key";
        var hint = WeaponHint(current);
        var transition = hint == null ? null : _weapons.TomeAction(current);
        if (hint != null) nextCd = null;
        var nextHint = WeaponHint(next);
        _clock.WaitingForWeapon = hint != null;
        _clock.ObserveRecharge(_library.WaitForRecharge && cd.HasValue && !current.Auto &&
            current.Slot is not ("Swap" or "Conditional"), Now);
        NowKey.Text = hint == null ? Key(current) : transition != null ? Key(transition) :
            hint.StartsWith("Switch", StringComparison.Ordinal) ? "Swap" : "Wait";
        HighlightProfession(transition ?? current, hint == null ? next : current);
        Current.Text = hint ?? current.Name;
        NextKey.Text = hint != null ? Key(current) : next == null || nextHint != null ? "—" : Key(next);
        Upcoming.Text = hint != null ? current.Name : nextHint ?? next?.Name ?? "End";
        NowBadge.Background = cd.HasValue || hint != null ? Cooling : CurrentSlot;
        Counter.Foreground = cd.HasValue ? Cooling : CurrentSlot;
        NextHeading.Foreground = nextCd.HasValue ? Cooling : NextSlot;
        NextHeading.Text = nextCd.HasValue ? $"UP NEXT   ·   HUD {nextCd:0.#}s" :
            next != null && _layout != null ? "UP NEXT   ·   HUD —" : "UP NEXT";
        var state = _clock.Follow ? FollowLabel() : _clock.WaitingForRecharge ? "WAIT · CD" :
            _clock.Playing ? "TIMED" : _clock.Finished ? "DONE" : "PAUSED";
        Counter.Text = $"{state}   ·   {index + 1} / {_steps.Length}" +
            (cd.HasValue ? $"   ·   HUD {cd:0.#}s" : _layout != null ? "   ·   HUD —" : "");
        Play.Content = _clock.Playing ? "Pause" : _clock.Finished ? "Replay" : "Start";
        _strip?.ShowCue(NowKey.Text, Current.Text, NextKey.Text, _clock.Playing);
        _strip?.ShowCooldown(cd, nextCd, _clock.WaitingForRecharge);
        if (_clock.Follow) _strip?.ShowFollow(FollowLabel(compact: true), _canAdvance);
        if (hint != null)
        {
            Counter.Text = $"{_weapons.Label} · {current.Name}";
            _strip?.ShowWeaponHint(current.Name);
        }
        if (transition != null) ShowHighlights(transition, null, null, null);
        else ShowHighlights(current, next, cd, nextCd);
        if (Sequence.SelectedIndex == index) return;
        _changing = true;
        Sequence.SelectedIndex = index;
        Sequence.ScrollIntoView(Sequence.SelectedItem);
        _changing = false;
    }

    private void OpenLesson(object sender, RoutedEventArgs e)
    {
        Pause();
        if (_clock != null) ShowLesson(_steps[_clock.Index]);
    }

    private void ShowLesson(PracticeStep step)
    {
        var lesson = _plan?.Lessons.GetValueOrDefault(step.Id);
        SkillFacts.Text = lesson?.Facts ?? "";
        SkillDescription.Text = lesson?.Description ?? "";
        SkillFacts.Visibility = SkillFacts.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SkillDescription.Visibility = SkillDescription.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        PracticeTip.Text = SkillLesson.Tip(step, lesson);
        if (_plan != null && _library.HudSlot(_plan, step) is { Length: > 0 } slot &&
            _library.Key(_plan, step) is { Length: > 0 } key && key != slot)
            PracticeTip.Text = $"Slot {slot} is bound to {key}. " + PracticeTip.Text;
        if (SkillFacts.Text.Length + SkillDescription.Text.Length + PracticeTip.Text.Length == 0)
            PracticeTip.Text = "No skill details saved. Open the guide or reimport the build to refresh its skill data.";
        SkillLink.Visibility = step.Id > 0 || _plan?.Guide != null ? Visibility.Visible : Visibility.Collapsed;
        SkillLink.Content = step.Id > 0 ? "Open skill guide" : "Open build guide";
    }

    private void OpenSkill(object sender, RoutedEventArgs e)
    {
        if (_clock == null) return;
        Pause();
        var step = _steps[_clock.Index];
        if (step.Id > 0) LinkOpener.Open(Core.Links.ItemLinks.Wiki(step.Name));
        else if (_plan?.Guide is { } link && CombatArchive.IsBuild(link))
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { Status.Text = link; }
        }
    }

    private string? _playShortcutHint;

    private void OfferOverlay()
    {
        if (_stripDismissed || _strip != null || _clock == null || !_library.AutoHud ||
            _plan?.Source == "Manual" || Training.Visibility != Visibility.Visible) return;
        OpenStrip();
    }

    private void TogglePin(object sender, RoutedEventArgs e)
    {
        if (_strip != null) { _strip.Close(); return; }
        _stripDismissed = false;
        OpenStrip();
    }

    private void OpenStrip()
    {
        // An owned window would disappear when the user minimizes Companion to play.
        _strip = new PracticeStrip();
        _strip.Toggle += PlayPause;
        _strip.MouseRightButtonUp += OverlayMenu;
        _strip.Closed += (_, _) =>
        {
            _strip = null;
            _stripDismissed = true;
            _advance?.Dispose();
            _advance = null;
            _canAdvance = false;
            _shortcut?.Dispose();
            _shortcut = null;
            _playShortcutHint = null;
            _highlights?.Close();
            _highlights = null;
            Pin.Content = "Highlight in GW2";
            Status.Text = "Timed practice · Controls in this window";
            FollowHint();
            PracticeNotice.Notify(PracticeStatus.OverlayOff);
        };
        _shortcut = new HotkeyService(0x5052);
        _shortcut.Pressed += PlayPause;
        const int pageUp = 0x21; // VK_PRIOR
        _playShortcutHint = _shortcut.TryRegister(new(HotkeyModifiers.None, pageUp)) == null
            ? "Page Up to play or pause" : "Shortcut busy · Click the overlay to play or pause";
        Status.Text = _playShortcutHint + " · Mint = current · Purple = next · Amber = cooldown · Hover a marked skill for a tip";
        _highlights = new SkillHighlights();
        _strip.Show();
        ConfigureFollow();
        Pin.Content = "Hide overlay";
        Display();
        PracticeNotice.Notify(PracticeStatus.OverlayOn);
    }
}
