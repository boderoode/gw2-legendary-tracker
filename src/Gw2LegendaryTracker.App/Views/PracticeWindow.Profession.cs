using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Gw2LegendaryTracker.Core.Combat;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.Views;

public partial class PracticeWindow
{
    private readonly List<TextBlock> _slotLabels = [];
    private static readonly Brush CurrentSlot = new SolidColorBrush(Color.FromRgb(135, 227, 207));
    private static readonly Brush NextSlot = new SolidColorBrush(Color.FromRgb(193, 183, 255));

    private bool CanAssignProfession(PracticeStep step) => _plan != null && step.Id > 0 &&
        (step.Slot is "" or "Toolbelt" or "Profession" || _library.ProfessionSlot(_plan, step) > 0 ||
            PracticeLibrary.MorphNames.ContainsKey(step.Id));

    private void ChooseProfession(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PracticeStep step } button || _plan == null) return;
        Pause();
        var menu = new ContextMenu { PlacementTarget = button };
        AddProfessionOptions(menu, _plan, step);
        menu.IsOpen = true;
    }

    private void AddProfessionOptions(ContextMenu menu, PracticePlan plan, PracticeStep step)
    {
        var morph = PracticeLibrary.MorphNames.ContainsKey(step.Id);
        menu.Items.Add(new MenuItem { Header = step.Name, IsEnabled = false });
        for (var i = morph ? 2 : 1; i <= (morph ? 4 : 7); i++)
        {
            var slot = i;
            var key = _library.SlotKey($"F{i}", _library.ProfessionKeys[i - 1]);
            var item = new MenuItem { Header = $"F{i}   ·   {key}", IsChecked = _library.ProfessionSlot(plan, step) == i };
            item.Click += (_, _) => AssignSlot(plan, step.Id, slot);
            menu.Items.Add(item);
        }
        if (!morph)
        {
            var reset = new MenuItem { Header = "Use suggested slot" };
            reset.Click += (_, _) => AssignSlot(plan, step.Id, 0);
            menu.Items.Add(reset);
        }
        menu.Items.Add(new Separator());
    }

    private void AssignSlot(PracticePlan plan, int skill, int slot)
    {
        if (_busy || _closed || !ReferenceEquals(_plan, plan)) return;
        Pause();
        _library.AssignProfession(plan, skill, slot);
        RefreshBars();
    }

    private void ResetProfession(object sender, RoutedEventArgs e)
    {
        if (_plan == null) return;
        Pause();
        _library.ResetProfession(_plan);
        RefreshBars();
    }

    private void RefreshBars()
    {
        RenderBar();
        RenderProfession();
        RefreshKeys();
    }

    private void RenderProfession()
    {
        var plan = _plan;
        _slotLabels.Clear();
        ProfessionRows.Children.Clear();
        ProfessionPanel.Visibility = plan == null || plan.Source == "Manual" ? Visibility.Collapsed : Visibility.Visible;
        if (plan == null || plan.Source == "Manual") return;
        var steps = _library.Plans.Where(p => plan.Guide != null && p.Guide == plan.Guide)
            .SelectMany(p => p.Steps).Concat(plan.Steps).DistinctBy(s => s.Id).ToArray();
        var order = _library.MorphOrder(plan);
        var amalgam = order.Length == 3 || steps.Any(s => PracticeLibrary.MorphNames.ContainsKey(s.Id) || s.Id is 76642 or 76651)
            || plan.Guide?.Contains("/engineer/condition-amalgam-", StringComparison.Ordinal) == true;
        var saved = _library.MorphBars.ContainsKey(plan.Guide ?? plan.Title);
        ProfessionPanel.Header = amalgam ? "Amalgam · Tool belt and morphs" : "Profession skills · F1–F7";
        ProfessionHint.Text = (amalgam ? (saved ? "Saved morph order." :
            order.Length == 3 ? "Guide order. Check F2–F4 against your bar." : "Select your morphs or reimport the guide.") :
            "Use Slot beside a skill to change its assignment.") + " Keys apply across builds.";
        for (var i = 1; i <= (amalgam ? 5 : 7); i++)
        {
            var slot = i;
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var box = new TextBox { Width = 90, MaxLength = 20, Text = _library.SlotKey($"F{i}", _library.ProfessionKeys[i - 1]),
                Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(5, 3, 5, 3) };
            AutomationProperties.SetName(box, $"Profession skill {i} key");
            DockPanel.SetDock(box, Dock.Right);
            row.Children.Add(box);
            var label = new TextBlock { Text = $"F{i}", Width = 32, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            _slotLabels.Add(label);
            row.Children.Add(label);
            if (amalgam && i is >= 2 and <= 4)
            {
                var combo = new ComboBox
                {
                    ItemsSource = PracticeLibrary.MorphNames.OrderBy(k => k.Value).ToArray(),
                    SelectedValuePath = "Key", DisplayMemberPath = "Value",
                    SelectedValue = order.Length == 3 ? order[i - 2] : 0
                };
                AutomationProperties.SetName(combo, $"F{i} morph");
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.IsLoaded && combo.SelectedValue is int id) AssignSlot(plan, id, slot);
                };
                row.Children.Add(combo);
            }
            else
            {
                var names = steps.Where(s => _library.ProfessionSlot(plan, s) == slot).Select(s => s.Name).Distinct().ToArray();
                var text = names.Length > 0 ? string.Join(" / ", names) :
                    amalgam && slot == 1 ? plan.HealToolbelt == 29772 ? "Bandage Self" : "Heal tool belt" :
                    amalgam && slot == 5 ? "Evolve" : "—";
                row.Children.Add(new TextBlock { Text = text, ToolTip = text, TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center });
            }
            ProfessionRows.Children.Add(row);
            box.TextChanged += (_, _) =>
            {
                _library.ProfessionKeys[slot - 1] = box.Text.Trim();
                RefreshKeys();
            };
        }
    }

    private void HighlightProfession(PracticeStep current, PracticeStep? next)
    {
        if (_plan == null) return;
        var now = _library.ProfessionSlot(_plan, current);
        var upcoming = next == null ? 0 : _library.ProfessionSlot(_plan, next);
        for (var i = 0; i < _slotLabels.Count; i++)
        {
            var label = _slotLabels[i];
            if (i + 1 == now) label.Foreground = CurrentSlot;
            else if (i + 1 == upcoming) label.Foreground = NextSlot;
            else label.ClearValue(TextBlock.ForegroundProperty);
        }
    }
}
