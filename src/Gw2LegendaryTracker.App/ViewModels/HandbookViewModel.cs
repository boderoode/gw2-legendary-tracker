using Gw2LegendaryTracker.Core.Collections;
using Gw2LegendaryTracker.Core.Handbook;
using Gw2LegendaryTracker.Core.Settings;
using System.Windows.Input;

namespace Gw2LegendaryTracker.App.ViewModels;

/// <summary>MumbleLink identifies a map, never a difficulty scale, boss or phase.</summary>
public sealed class HandbookViewModel : ObservableObject
{
    private readonly Action<Func<SessionSettings, SessionSettings>> _save;
    private FractalScale _scale;
    private InstanceGuide _raid;
    private Encounter _boss;
    private bool _follow;
    private GameLinkState _state;
    private int? _map;
    private InstanceGuide? _detected;
    private IReadOnlyList<FractalScale> _choices = HandbookCatalog.Scales;
    private int _tier;
    private DateOnly _day = DateOnly.FromDateTime(DateTime.UtcNow);
    private string _ar = "";
    private readonly Dictionary<string, string> _drafts = [];
    private Dictionary<string, string> _notes;

    public HandbookViewModel(SessionSettings session, Action<Func<SessionSettings, SessionSettings>> save)
    {
        _save = save;
        _notes = session.EncounterNotes is null ? [] : new(session.EncounterNotes);
        SelectRunCommand = new RelayCommand<FractalRun>(run =>
        {
            if (IsFractal && !IsFiltered && Today.Any(item => item.Scale == run.Scale))
            {
                Scale = run.Scale;
            }
        });
        MoveBossCommand = new RelayCommand<string>(direction =>
        {
            if (direction == "next" && HasNext)
            {
                Boss = Raid.Encounters[BossIndex + 1];
            }
            else if (direction == "previous" && HasPrevious)
            {
                Boss = Raid.Encounters[BossIndex - 1];
            }
        });
        ToggleFocusCommand = new RelayCommand(() =>
        {
            IsFocused = !IsFocused;
            RaiseAllPropertiesChanged();
        });
        SaveNoteCommand = new RelayCommand(SaveNote);
        _scale = HandbookCatalog.Scales.FirstOrDefault(x => x.Level == session.FractalLevel) ?? HandbookCatalog.Scales[0];
        BrowseTierCommand = new RelayCommand<string>(value =>
        {
            if (value is "0" or "1" or "2" or "3" or "4")
            {
                _tier = value[0] - '0';
                if (!IsFiltered && _tier > 0 && _tier != _scale.Tier)
                {
                    _scale = HandbookCatalog.Scales.First(item => item.Tier == _tier);
                    var level = _scale.Level;
                    _save(s => s with { FractalLevel = level });
                }
                Refresh();
            }
        });
        _follow = session.FollowGame;
        _raid = HandbookCatalog.Raids.FirstOrDefault(x => x.MapId == session.RaidMap) ?? HandbookCatalog.Raids[0];
        _boss = _raid.Encounters.FirstOrDefault(x => x.Name == session.Boss) ?? _raid.Encounters[0];
    }

    public bool IsFractal { get; private set; }
    public string SavedScale => _scale.Label;
    public string SavedBoss => _boss.Name;
    public ICommand SelectRunCommand { get; }
    public ICommand ToggleFocusCommand { get; }
    public ICommand MoveBossCommand { get; }
    public ICommand SaveNoteCommand { get; }
    public bool IsFocused { get; private set; }
    public string FocusLabel => IsFocused ? "Show setup" : "Focus mode";
    private int BossIndex => Array.IndexOf(Raid.Encounters, Boss);
    public bool HasSequence => !IsFractal && Raid.Encounters.Length > 1;
    public bool HasPrevious => HasSequence && BossIndex > 0;
    public bool HasNext => HasSequence && BossIndex < Raid.Encounters.Length - 1;
    public string Sequence => $"Encounter {BossIndex + 1} of {Raid.Encounters.Length}";
    public string NextLabel => HasNext ? $"Next  →  {Raid.Encounters[BossIndex + 1].Name}" : "Next";

    public IReadOnlyList<FractalRun> Today => FractalRotation.ForDay(_day, _scale.Tier)
        .Select(run => run with { Selected = run.Scale == _scale }).ToArray();
    public string TodayLabel => FormattableString.Invariant($"Today  ·  Tier {_scale.Tier}  ·  {_day:d MMM} UTC");
    public string TodayHint => _scale.Tier switch
    {
        1 => "Optional runs. Recommended requires the exact scale. Resets at 00:00 UTC.",
        4 => "Tier 4 dailies also count for lower tiers. Resets at 00:00 UTC.",
        _ => "Recommended requires the exact scale and Follows Advice mastery. Resets at 00:00 UTC.",
    };

    public void RefreshDay(DateTimeOffset now)
    {
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        if (_day != day)
        {
            _day = day;
            RaisePropertyChanged(nameof(Today));
            RaisePropertyChanged(nameof(TodayLabel));
        }
    }

    // AR belongs to the equipped loadout. Never infer it from account reward level.
    public string AgonyInput
    {
        get => _ar;
        set
        {
            _ar = value;
            RaisePropertyChanged(nameof(AgonyAdvice));
            RaisePropertyChanged(nameof(InfusionExample));
        }
    }

    public string InfusionExample
    {
        get
        {
            if (Scale == null) return "Choose a scale to see an infusion example.";
            if (!int.TryParse(_ar, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ar)
                || ar is < 0 or > 999) return "Enter your current AR above to try a +9 infusion example.";
            var gap = Scale.AgonyResistance - ar;
            if (gap <= 0) return $"Your {ar} AR already meets the scale {Scale.Level} recommendation.";
            var slots = (gap + 8) / 9;
            return $"Example for scale {Scale.Level}   ·   {ar} AR + {slots} × 9 = {ar + slots * 9} AR. " +
                $"This assumes {slots} empty active infusion slot{(slots == 1 ? "" : "s")}. Replacing a +7 with a +9 adds only 2 AR.";
        }
    }

    public string AgonyAdvice
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_ar))
            {
                return "Optional · Enter the AR on your current gear.";
            }

            if (!int.TryParse(_ar, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ar))
            {
                return "Enter a whole number, such as 60.";
            }

            var max = HandbookCatalog.Scales.Last(s => s.AgonyResistance <= ar).Level;
            var result = Scale is not { } scale ? "Choose your scale" :
                scale.AgonyResistance > ar ? $"Short by {scale.AgonyResistance - ar} AR" : "Meets recommended AR";
            return $"{result}  ·  {ar} AR meets the target up to scale {max}.";
        }
    }

    private string NoteKey => IsFractal ? $"fractal:{(Scale ?? _choices[0]).Guide.MapId}" : $"raid:{Raid.MapId}:{Boss.Name}";
    public string SavedNote => _notes.GetValueOrDefault(NoteKey) ?? "";
    public bool HasNote => SavedNote.Length > 0;
    public string DraftNote
    {
        get => _drafts.GetValueOrDefault(NoteKey) ?? SavedNote;
        set
        {
            _drafts[NoteKey] = value;
            RaisePropertyChanged(nameof(NoteChanged));
            RaisePropertyChanged(nameof(NoteAction));
        }
    }
    public bool NoteChanged => DraftNote.Trim() != SavedNote;
    public string NoteAction => !NoteChanged ? "Save note" : string.IsNullOrWhiteSpace(DraftNote) ? "Remove note" : "Save note";

    private void SaveNote()
    {
        if (!NoteChanged)
        {
            return;
        }

        var notes = new Dictionary<string, string>(_notes);
        if (string.IsNullOrWhiteSpace(DraftNote))
        {
            notes.Remove(NoteKey);
        }
        else
        {
            notes[NoteKey] = DraftNote.Trim();
        }

        _drafts.Remove(NoteKey);
        _notes = notes;
        _save(s => s with { EncounterNotes = notes });
        RaiseAllPropertiesChanged();
    }

    public ICommand BrowseTierCommand { get; }
    public string ScaleLabel => IsFiltered || _tier == 0 ? "Fractal scale" : $"Fractal scale  ·  Tier {_tier}";

    public bool FollowGame
    {
        get => _follow;
        set
        {
            if (_follow == value)
            {
                return;
            }

            _follow = value;
            _save(s => s with { FollowGame = value });
            Refresh();
        }
    }

    public IReadOnlyList<FractalScale> Scales => _choices;

    public FractalScale? Scale
    {
        get => _choices.Contains(_scale) ? _scale : null;
        set
        {
            if (value is null || value == _scale || !_choices.Contains(value))
            {
                return;
            }

            _scale = value;
            _save(s => s with { FractalLevel = value.Level });
            RaiseAllPropertiesChanged();
        }
    }

    public IReadOnlyList<InstanceGuide> Raids { get; } = HandbookCatalog.Raids;

    public InstanceGuide Raid
    {
        get => FollowingRaid ? _detected! : _raid;
        set
        {
            if (value is null || value == Raid)
            {
                return;
            }

            if (FollowingRaid)
            {
                _follow = false;
            }

            SelectBoss(value, value.Encounters[0]);
        }
    }

    public Encounter Boss
    {
        get => IsFractal ? (Scale ?? _choices[0]).Guide.Encounters[0]
            : Raid == _raid ? _boss : Raid.Encounters[0];
        set
        {
            if (!IsFractal && value is not null && Raid.Encounters.Contains(value) && value != Boss)
            {
                SelectBoss(Raid, value);
            }
        }
    }

    private bool FollowingRaid => !IsFractal && FollowGame && _detected is not null && Raids.Contains(_detected);
    public bool IsFiltered => _follow && IsFractal && _detected is not null && !Raids.Contains(_detected);
    public string Location => IsFractal ? (Scale ?? _choices[0]).Guide.Name : Raid.Name;
    public Uri GuideLink
    {
        get
        {
            var title = IsFractal ? Location + " Fractal" : Location.Split('·')[^1].Trim();
            title = title.Replace('’', '\'').Replace("Voice and Claw", "Voice of the Fallen and Claw of the Fallen", StringComparison.Ordinal);
            return new Uri("https://wiki.guildwars2.com/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_')));
        }
    }
    public string Difficulty => IsFractal
        ? Scale is { } level ? $"Tier {level.Tier}   ·   Scale {level.Level}   ·   Recommended AR {level.AgonyResistance}"
            : IsFocused ? "Scale unknown   ·   Choose a scale in setup for AR" : "Select your scale to see recommended AR"
        : IsFocused ? "Normal mode   ·   Manual encounter selection" : "Normal mode   ·   Select the encounter you’re playing";

    public string Connection => _state switch
    {
        GameLinkState.Stale => "Game signal paused  ·  Browsing saved selection",
        GameLinkState.Live when _detected is null => $"Connected  ·  Map {_map} has no matching guide",
        GameLinkState.Live when FollowingRaid || IsFiltered => $"Live map  ·  {_detected!.Name}",
        GameLinkState.Live => $"In game  ·  {_detected!.Name}  ·  Browsing manually",
        _ => "Waiting for GW2  ·  Browse offline",
    };

    public void Open(bool isFractal)
    {
        IsFractal = isFractal;
        IsFocused = false;
        RefreshDay(DateTimeOffset.UtcNow);
        _tier = 0;
        _state = GameLinkState.NotRunning;
        _map = null;
        _detected = null;
        Refresh();
    }

    public void Observe(GameLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var map = link.State == GameLinkState.Live ? link.Position?.MapId : null;
        if (_map == map && _state == link.State)
        {
            return;
        }

        _state = link.State;
        _map = map;
        _detected = map is { } id ? HandbookCatalog.ForMap(id) : null;
        Refresh();
    }

    private void SelectBoss(InstanceGuide raid, Encounter boss)
    {
        _raid = raid;
        _boss = boss;
        _save(s => s with { RaidMap = raid.MapId, Boss = boss.Name, FollowGame = _follow });
        RaiseAllPropertiesChanged();
    }

    private void Refresh()
    {
        _choices = HandbookCatalog.Scales;
        if (IsFiltered)
        {
            _tier = 0;
            _choices = HandbookCatalog.Scales.Where(s => s.Guide == _detected).ToArray();
        }
        else if (_tier > 0)
        {
            _choices = HandbookCatalog.Scales.Where(s => s.Tier == _tier).ToArray();
        }

        RaiseAllPropertiesChanged();
    }
}
