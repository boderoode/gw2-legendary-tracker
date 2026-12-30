using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Gw2LegendaryTracker.Infrastructure.Combat;

namespace Gw2LegendaryTracker.App.Views;

public partial class PracticeWindow
{
    private void FilterTrial(object sender, SelectionChangedEventArgs e)
    {
        if (_changing) return;
        _library.PreferredWeapon = Weapon.SelectedIndex > 0 ? Weapon.SelectedItem as string : null;
        _library.PreferredRole = Role.SelectedIndex > 0 ? Role.SelectedItem as string : null;
        RefreshTrials();
        SaveLocal();
    }

    private void RefreshTrials()
    {
        var matches = _library.Matches().ToArray();
        var previous = Build.SelectedItem as BuildTrial;
        Build.ItemsSource = matches;
        Build.SelectedItem = matches.FirstOrDefault(t => t == previous) ?? matches.FirstOrDefault();
        MatchCount.Text = matches.Length > 0 ? $"{matches.Length} matches · Sorted by your play-again rating" : "No match · Try a wider selection";
        if (matches.Length == 0)
        {
            Gear.Text = "";
            Question.Text = "No build in this shortlist uses both preferences.";
            Timing.SelectedIndex = Movement.SelectedIndex = Recovery.SelectedIndex = Again.SelectedIndex = 0;
            Note.Clear();
        }
    }

    private void ChooseTrial(object? sender, SelectionChangedEventArgs? e)
    {
        if (Build.SelectedItem is not BuildTrial trial) return;
        Gear.Text = trial.Equipment;
        Link.Text = trial.Guide;
        Question.Text = trial.Question;
        var rating = _library.Ratings.GetValueOrDefault(trial.Name);
        Timing.SelectedIndex = rating?.Timing ?? 0;
        Movement.SelectedIndex = rating?.Movement ?? 0;
        Recovery.SelectedIndex = rating?.Recovery ?? 0;
        Again.SelectedIndex = rating?.Again ?? 0;
        Note.Text = rating?.Note ?? "";
        RenderScores();
    }

    private void RenderScores()
    {
        static string Score(int n) => n > 0 ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";
        Scores.Text = "Favorite   ·   " + (_library.Favorite ?? "Undecided") + "\n" +
            string.Join("\n", _library.Ratings.Select(r =>
                $"{r.Key}    ·    Timing {Score(r.Value.Timing)}    ·    Movement {Score(r.Value.Movement)}    ·    Recovery {Score(r.Value.Recovery)}    ·    Again {Score(r.Value.Again)}" +
                (r.Value.Note.Length > 0 ? "\n" + r.Value.Note : "")));
    }

    private void SaveTrial(object sender, RoutedEventArgs e)
    {
        if (Build.SelectedItem is not BuildTrial trial) return;
        _library.Ratings[trial.Name] = new(Timing.SelectedIndex, Movement.SelectedIndex,
            Recovery.SelectedIndex, Again.SelectedIndex, Note.Text.Trim());
        SaveLocal();
        RefreshTrials();
    }

    private void Favorite(object sender, RoutedEventArgs e)
    {
        if (Build.SelectedItem is not BuildTrial trial) return;
        _library.Favorite = _library.Favorite == trial.Name ? null : trial.Name;
        SaveLocal();
        RenderScores();
    }

    private void UseTrial(object sender, RoutedEventArgs e)
    {
        if (Build.SelectedItem is not BuildTrial trial) return;
        Link.Text = trial.Guide;
        ShowPanel(Training);
        Status.Text = $"{trial.Name} · Choose Import rotation to fetch its public benchmark.";
    }

    private void Guide(object sender, RoutedEventArgs e)
    {
        if (Build.SelectedItem is not BuildTrial trial) return;
        try { Process.Start(new ProcessStartInfo(trial.Guide) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { Status.Text = trial.Guide; }
    }
}
