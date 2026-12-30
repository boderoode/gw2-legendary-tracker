using System.Windows;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.App.Views;

public partial class PracticeWindow
{
    internal Func<string, CancellationToken, Task<WeaponLoadout?>>? ReadWeapons { get; init; }
    private WeaponLoadout? _equipment;
    private WeaponBar? _visibleLand;
    private WeaponLoadout? _applied;
    private int[] _sourceIndices = [];
    private bool _readingWeapons;
    private long _nextWeapons;

    private void ClearWeapons()
    {
        _nextWeapons = 0;
        _equipment = null;
        _visibleLand = null;
        ApplyWeapons();
    }

    private async Task RefreshWeaponsAsync(string character, int version)
    {
        if (ReadWeapons == null || _readingWeapons || Now < _nextWeapons) return;
        _readingWeapons = true;
        _nextWeapons = Now + 60000;
        try
        {
            var weapons = await ReadWeapons(character, _stop.Token);
            if (_closed || version != _profileVersion) return;
            _equipment = weapons;
            ApplyWeapons();
        }
        catch (Exception ex) when (ex is Core.Gw2.Gw2ApiException or System.IO.IOException or UnauthorizedAccessException
            or System.Security.Cryptography.CryptographicException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (!_closed && version == _profileVersion)
            {
                _equipment = null;
                ApplyWeapons();
            }
        }
        finally { _readingWeapons = false; }
    }

    private void ObserveLandWeapons(WeaponBar bar)
    {
        if (bar.Main == null || bar.Off == null || bar.Main is WeaponBar.Justice or "Trident" or "Speargun" ||
            WeaponBar.Kit(bar.Main) || _visibleLand == bar) return;
        _visibleLand = bar;
        ApplyWeapons();
    }

    private WeaponLoadout? CurrentWeapons()
    {
        if (!_library.AutoHud || _plan == null || _plan.Source == "Manual" ||
            _profession?.Matches(_plan.Guide) == false) return null;
        // A single bar observation must never discard the other equipped set.
        return _equipment ?? (_visibleLand == null ? null : new(_visibleLand));
    }

    private void ApplyWeapons()
    {
        if (_plan == null) return;
        if (_applied != CurrentWeapons()) ResetSteps(preserve: true);
        else ShowWeapons();
    }

    private void ShowWeapons()
    {
        WeaponSummary.Visibility = _applied == null ? Visibility.Collapsed : Visibility.Visible;
        WeaponCatalog.Visibility = Visibility.Collapsed;
        if (_applied == null) return;
        var source = _applied == _equipment ? "Equipped" : "Visible weapons";
        var original = _plan?.Steps.Count(s => Autos.IsChecked == true || !s.Auto) ?? 0;
        var skipped = original - _steps.Length;
        WeaponSummary.Text = $"{source} · {_applied.Label}" +
            (_steps.Length == 0 ? " · No matching actions in this guide" :
            skipped > 0 ? $" · Adapted practice ({skipped} steps omitted)" : "");
        if (_profession == null) return;
        var sections = new List<string>();
        void Describe(WeaponBar bar)
        {
            var slots = WeaponIndex.ForBar(_profession.Profession, bar).GroupBy(s => s.Slot)
                .Select(g => $"{g.Key}   {string.Join(" / ", g.Select(s => s.Name).Distinct())}").ToArray();
            if (slots.Length > 0) sections.Add(bar.Label + "\n" + string.Join("\n", slots));
        }
        Describe(_applied.First);
        if (_applied.Second != null) Describe(_applied.Second);
        if (_profession.SpecializationId == 62) Describe(new(WeaponBar.Justice, WeaponBar.Justice));
        if (sections.Count == 0) return;
        WeaponSkills.Text = string.Join("\n\n", sections);
        WeaponCatalog.Visibility = Visibility.Visible;
    }
}
