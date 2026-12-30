using System.Windows;
using Gw2LegendaryTracker.App.Services;
using Gw2LegendaryTracker.App.ViewModels;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.Views;

public partial class PracticeWindow
{
    internal DpsViewModel? Dps { get; init; }
    private readonly PracticeSignals _signals = new();
    private HotkeyService? _advance;
    private long _waitingSince;
    private int _recentTimerSkill;
    private long _ignoreStrikeUntil;
    private string? _lastEvidence;
    private bool _canAdvance;
    private string? _previousStatus;

    private void ChangeFollow(object sender, RoutedEventArgs e)
    {
        Pause();
        ConfigureFollow();
        Display();
    }

    private void ConfigureFollow()
    {
        Follow.IsEnabled = _library.AutoHud && _plan != null && _plan.Source != "Manual";
        var follow = Follow.IsEnabled && Follow.IsChecked == true;
        Speed.IsEnabled = !follow;
        Paced.IsEnabled = !follow && _plan?.Source != "Manual";
        if (_clock != null) _clock.Follow = follow;
        if (follow && _previousStatus == null) _previousStatus = Status.Text;
        if (!follow && _previousStatus != null)
        {
            Status.Text = _previousStatus;
            _previousStatus = null;
        }
        _advance?.Dispose();
        _advance = null;
        _canAdvance = false;
        if (follow && _strip != null)
        {
            _advance = new HotkeyService(0x5053);
            _advance.Pressed += (_, _) =>
            {
                if (!_busy && !_closed && Training.Visibility == Visibility.Visible &&
                    (_area?.CanRead() == true || IsActive)) AdvancePractice("Manual");
            };
            _canAdvance = _advance.TryRegister(new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x4E)) == null;
        }
        ResetFollow();
        FollowHint();
    }

    private void FollowHint()
    {
        if (_clock?.Follow != true) return;
        var skip = _canAdvance ? "Ctrl+Alt+N" : "Step";
        var play = _playShortcutHint ?? "Follow play";
        Status.Text = $"{play} · A new cooldown or matching hit advances the cue. Use {skip} for missing signals.";
    }

    private void ResetFollow()
    {
        _waitingSince = Now;
        _lastEvidence = null;
        _signals.Clear();
    }

    private void AdvancePractice(string reason)
    {
        if (_clock is not { Follow: true, Finished: false } clock) return;
        _waitingSince = Now;
        if (reason == "Cooldown")
        {
            // A projectile can land after its cooldown has already moved the cue.
            _recentTimerSkill = _steps[clock.Index].Id;
            _ignoreStrikeUntil = _waitingSince + 1500;
        }
        _lastEvidence = reason;
        clock.Advance(_waitingSince);
        Display();
    }

    private string FollowLabel(bool compact = false)
    {
        if (_clock?.Finished == true) return "DONE";
        if (_clock?.Playing != true) return "PAUSED";
        if (_stableFrames < 3) return "WAIT FOR HUD";
        var source = Dps?.PracticeBridge?.Status == BridgeStatus.Connected ? "HUD + HIT" : "HUD";
        return compact || _lastEvidence == null ? source : $"{source} · Last {_lastEvidence}";
    }

    private void ReadSignals(HudScan scan, long sampledAt)
    {
        if (_clock is not { Follow: true, Playing: true } clock || _plan == null ||
            sampledAt <= _waitingSince) return;
        var step = _steps[clock.Index];
        if (WeaponHint(step) != null) return;
        var target = _library.HudSlot(_plan, step);
        var onset = false;
        var weaponTimers = 0;
        foreach (var (slot, raw) in scan.Values)
        {
            var started = _signals.Observe(slot, raw, _cooldowns.Get(slot, sampledAt), sampledAt);
            if (started != 0 && slot is "1" or "2" or "3" or "4" or "5") weaponTimers++;
            if (slot == target && started > _waitingSince) onset = true;
        }
        if (_stableFrames < 3 || _library.UtilityConflict(_plan, _library.UtilityIndex(_plan, step))) return;
        if ((step.Id != _recentTimerSkill || sampledAt >= _ignoreStrikeUntil) &&
            Dps?.PracticeBridge is { Status: BridgeStatus.Connected } bridge &&
            bridge.Strikes.Matches(step.Id, _waitingSince, Now))
            AdvancePractice("Hit");
        else if (onset && !step.Auto && step.Slot is not ("Swap" or "Conditional") &&
            !(weaponTimers > 1 && target is "1" or "2" or "3" or "4" or "5"))
            AdvancePractice("Cooldown");
    }
}
