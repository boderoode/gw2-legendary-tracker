using System.Windows.Input;
using Gw2LegendaryTracker.Core.Settings;
using Gw2LegendaryTracker.Core.Combat;

namespace Gw2LegendaryTracker.App.ViewModels;

public sealed class HomeViewModel : ObservableObject
{
    private readonly Action<SessionSettings> _save;
    private SessionSettings _session;
    private bool _choosing = true;

    public HomeViewModel(SessionSettings? session, Action<SessionSettings> save)
    {
        _session = session ?? new();
        _save = save;
        Chapter = _session.Chapter;
        Objective = _session.Objective;
        StartCommand = new RelayCommand<string>(Start);
        ContinueCommand = new RelayCommand(() => Start(_session.Activity));
        Handbook = new HandbookViewModel(_session, changes => Update(changes(_session)));
        SaveStoryCommand = new RelayCommand(SaveStory);
    }

    public ICommand StartCommand { get; }
    public ICommand ContinueCommand { get; }
    public HandbookViewModel Handbook { get; }
    public ICommand SaveStoryCommand { get; }
    public ProfessionDrill? Drill { get; private set; }
    public GameProfession? Player { get; private set; }
    public bool HasDrill => Drill != null;
    public string? ActiveProfession { get; private set; }
    public string DrillTitle => $"{ActiveProfession}   ·   {Drill?.Topic}";
    public bool AnswerVisible { get; set; }

    public void ObserveProfession(GameProfession? player)
    {
        Player = player;
        if (ActiveProfession == player?.Name) return;
        ActiveProfession = player?.Name;
        Drill = player == null ? null : ProfessionDrill.For(player);
        AnswerVisible = false;
        RaisePropertyChanged(nameof(Drill));
        RaisePropertyChanged(nameof(HasDrill));
        RaisePropertyChanged(nameof(ActiveProfession));
        RaisePropertyChanged(nameof(DrillTitle));
        RaisePropertyChanged(nameof(AnswerVisible));
    }

    public bool Choosing => _choosing;
    public string? Activity => _session.Activity;
    public bool CanContinue => Activity is "Masteries" or "Story" or "Fractals" or "Raids";
    public string ContinueLabel => Activity switch
    {
        "Fractals" => $"Continue  ·  Fractal {Handbook.SavedScale}",
        "Raids" => $"Continue  ·  {Handbook.SavedBoss}",
        _ => $"Continue  ·  {Activity}",
    };
    public bool IsMasteries => Activity == "Masteries";
    public bool IsStory => Activity == "Story";
    public bool HasGuide => Activity is "Fractals" or "Raids";
    public string Chapter { get; set; }
    public string Objective { get; set; }
    public string StoryTitle => string.IsNullOrWhiteSpace(_session.Chapter) ? "Choose a chapter" : _session.Chapter;
    public string StoryStep => string.IsNullOrWhiteSpace(_session.Objective)
        ? "Open your Story Journal and enter the next objective you want to tackle."
        : _session.Objective;
    public string? StoryNotice { get; private set; }

    public string Lesson => Activity == "Fractals" ? "How does Agony Resistance work?" : "What is a subgroup?";
    public string Explanation => Activity == "Fractals"
        ? "Agony drains health in higher fractals. Agony Resistance (AR) reduces that damage. Put Agony Infusions in infusion slots on equipped ascended or legendary gear. Check your current AR against the recommendation for the scale you selected."
        : "A subgroup is a smaller team within the squad. Many boons reach only five targets and prioritize nearby members of the same subgroup. Find your support players in the squad panel and stay close when the encounter allows it.";

    public void Reset()
    {
        _choosing = true;
        RaiseAllPropertiesChanged();
    }

    private void Start(string? activity)
    {
        if (activity is not ("Masteries" or "Story" or "Fractals" or "Raids"))
        {
            return;
        }

        _choosing = false;
        StoryNotice = null;
        Handbook.Open(activity == "Fractals");
        Update(_session with { Activity = activity });
    }

    private void SaveStory()
    {
        if (string.IsNullOrWhiteSpace(Chapter) || string.IsNullOrWhiteSpace(Objective))
        {
            StoryNotice = "Enter both a chapter and a next objective.";
            RaisePropertyChanged(nameof(StoryNotice));
            return;
        }

        StoryNotice = "Story objective updated.";
        Update(_session with { Chapter = Chapter.Trim(), Objective = Objective.Trim() });
    }

    private void Update(SessionSettings session)
    {
        _session = session;
        _save(session);
        RaiseAllPropertiesChanged();
    }
}
