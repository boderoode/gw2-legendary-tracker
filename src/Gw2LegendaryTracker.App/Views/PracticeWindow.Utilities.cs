using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.Views;

public partial class PracticeWindow
{
    private void OverlayMenu(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_busy || _clock == null || _plan == null || Training.Visibility != Visibility.Visible) return;
        e.Handled = true;
        var plan = _plan;
        var step = _steps[_clock.Index];
        Pause();
        var menu = new ContextMenu { PlacementTarget = _strip };
        void Option(string title, Action run)
        {
            var item = new MenuItem { Header = title };
            item.Click += (_, _) =>
            {
                if (!_busy && _plan == plan && !_closed) run();
            };
            menu.Items.Add(item);
        }
        if (CanAssignProfession(step)) AddProfessionOptions(menu, plan, step);
        if (step.Id > 0 && step.Slot is "Utility" or "" && _library.ProfessionSlot(plan, step) == 0 &&
            !PracticeLibrary.MorphNames.ContainsKey(step.Id))
        {
            var source = plan.Utilities.FirstOrDefault(s => s.FlipSkill == step.Id) ?? step;
            menu.Items.Add(new MenuItem { Header = source.Name, IsEnabled = false });
            for (var i = 0; i < 3; i++)
            {
                var index = i;
                Option($"Utility {i + 1}   ·   {UtilityKey(i)}", () =>
                {
                    _library.AssignUtility(plan, index, source.Id);
                    RenderBar();
                    RefreshKeys();
                });
            }
            menu.Items.Add(new Separator());
        }
        Option("Next step", () => StepOnce(sender, e));
        Option("Restart selection", () => Restart(sender, e));
        menu.IsOpen = true;
    }

    private string UtilityKey(int index) => _library.SlotKey($"{index + 7}", _library.UtilityKeys[index]);

    private void RenderBindings()
    {
        if (_plan == null) return;
        string Label(PracticeStep step)
        {
            if (_plan.Bindings.ContainsKey(step.Id)) return "Personal key";
            var slot = _library.HudSlot(_plan, step);
            if (_library.UtilityConflict(_plan, _library.UtilityIndex(_plan, step)))
                return $"Slot {slot} · different skill in GW2";
            if (_library.HudKeys.TryGetValue(slot, out var label) && label == _library.Key(_plan, step))
                return $"Slot {slot} · GW2 label";
            var profession = _library.ProfessionSlot(_plan, step);
            if (profession > 0) return $"F{profession} · profession skill";
            if (PracticeLibrary.MorphNames.ContainsKey(step.Id)) return "Choose F2–F4";
            var index = _library.UtilityIndex(_plan, step);
            if (index >= 0) return $"Utility {index + 1} · edit slot above";
            if (WeaponIndex.Lookup(step.Id) is { } weapon) return $"{weapon.Weapon} · slot {weapon.Slot}";
            return step.Slot.Length == 0 ? "Set key" :
                step.Slot.Replace('_', ' ') + (step.DefaultKey.Length > 0 ? " · suggested" : "");
        }
        Keys.ItemsSource = _steps.DistinctBy(s => s.Id).Select(s => new
        {
            s.Name, s.Id, Key = _library.Key(_plan, s), Slot = Label(s),
            Step = s, SlotVisible = CanAssignProfession(s) ? Visibility.Visible : Visibility.Collapsed,
            Mapped = (_library.UtilityIndex(_plan, s) >= 0 || _library.ProfessionSlot(_plan, s) > 0) && !_plan.Bindings.ContainsKey(s.Id)
        }).ToArray();
    }

    private void RenderBar()
    {
        UtilityRows.Children.Clear();
        var plan = _plan;
        UtilityPanel.Visibility = plan == null || plan.Source == "Manual" ? Visibility.Collapsed : Visibility.Visible;
        if (plan == null || plan.Source == "Manual") return;
        var bar = _library.Bar(plan);
        var choices = _library.Plans.Where(p => plan.Guide != null && p.Guide == plan.Guide)
            .SelectMany(p => p.Steps).Concat(plan.Steps).Concat(plan.Utilities)
            .Where(s => s.Id > 0 && (s.Slot is "Utility" or "" || bar.Contains(s.Id)))
            .Where(s => _library.ProfessionSlot(plan, s) == 0 && !PracticeLibrary.MorphNames.ContainsKey(s.Id))
            .Where(s => !plan.Utilities.Any(u => u.FlipSkill == s.Id))
            .Concat(bar.Where(id => id > 0).Select(id => new PracticeStep(id, $"Skill #{id}", 0)))
            .DistinctBy(s => s.Id).OrderBy(s => s.Name)
            .Prepend(new PracticeStep(0, "Unassigned", 0)).ToArray();
        BarHint.Text = (_library.UtilityBars.ContainsKey(plan.Guide ?? plan.Title) ? "Saved order." :
            _library.Equipped?.AppliesTo(plan) == true ? "Order from the equipped GW2 build." :
            plan.Utilities.Length == 3 ? "Guide order. Check against your bar." : "Choose the skills on your bar.") +
            " Order is per build. Keys apply to all builds. Personal keys below take priority.";
        for (var i = 0; i < 3; i++)
        {
            var index = i;
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var box = new TextBox { Width = 98, MaxLength = 20, Text = UtilityKey(i), Margin = new Thickness(8, 0, 0, 0) };
            AutomationProperties.SetName(box, $"Utility {i + 1} key");
            DockPanel.SetDock(box, Dock.Right);
            row.Children.Add(box);
            var conflict = _library.UtilityConflict(plan, index);
            row.Children.Add(new TextBlock { Text = conflict ? $"{i + 1}!" : $"{i + 1}", Width = 20,
                Foreground = conflict ? Cooling : Foreground, VerticalAlignment = VerticalAlignment.Center });
            var combo = new ComboBox { ItemsSource = choices, DisplayMemberPath = "Name", SelectedValuePath = "Id", SelectedValue = bar[i] };
            AutomationProperties.SetName(combo, $"Utility {i + 1} skill");
            row.Children.Add(combo);
            UtilityRows.Children.Add(row);
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedValue is not int id || _plan != plan || !combo.IsLoaded) return;
                _library.AssignUtility(plan, index, id);
                RenderBar();
                RefreshKeys();
            };
            box.TextChanged += (_, _) =>
            {
                _library.UtilityKeys[index] = box.Text.Trim();
                RefreshKeys();
            };
        }
    }

    private void RefreshKeys()
    {
        RenderBindings();
        UpdateHint();
        Display();
        _save.Stop();
        _save.Start();
    }
}
