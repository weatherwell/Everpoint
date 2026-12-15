using Everpoint.App.Controls;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Explore: in a phrase or a custom chord, try notes out without touching what is written. The tab strip dims,
/// your own notes stay on the neck faintly, every click is heard and lit, and the style chips (staccato, palm mute,
/// a bend…) shape the notes you try instead of the selected step.
/// </summary>
public partial class MainViewModel
{
    private bool _isExploring;
    private NoteStyle _exploreStyle = new();
    private Articulation _exploreTechnique = new();

    public bool IsExploreAvailable => IsPhraseMode || IsVoicingMode;

    public bool IsExploring
    {
        get => _isExploring;
        set
        {
            if (!SetField(ref _isExploring, value)) return;
            OnExploringChanged();
        }
    }

    /// <summary>The Edit / Explore switch.</summary>
    public System.Windows.Input.ICommand SetExploringCommand => _setExploringCommand ??= new RelayCommand(p => { if (p is bool on) IsExploring = on; });
    private System.Windows.Input.ICommand? _setExploringCommand;

    /// <summary>Exploring right now (switched on, in a mode that has it).</summary>
    private bool Exploring => _isExploring && IsExploreAvailable;

    private void OnExploringChanged()
    {
        OnPropertyChanged(nameof(IsExploreAvailable));
        OnPropertyChanged(nameof(ShowsExploreSwitch));
        OnPropertyChanged(nameof(PhraseLaneOpacity));
        OnPropertyChanged(nameof(IsLaneActive));
        OnStyleChanged();
        OnPropertyChanged(nameof(SelectedBend));
        OnPropertyChanged(nameof(IsRelease));
        OnPropertyChanged(nameof(IsVibrato));
        OnPropertyChanged(nameof(CanUseTechnique));
        Refresh();
    }

    private static IReadOnlyList<FretDot> AsGhosts(IReadOnlyList<FretDot> dots) =>
        dots.Select(d => d with { IsGhost = true }).ToList();

    /// <summary>One tried-out note: its length is the chosen duration, its style and bend the chosen ones.</summary>
    private void PlayExplored(int stringIndex, int fret)
    {
        var plain = _exploreStyle == new NoteStyle();
        var note = new VoicingNote(stringIndex, fret, Board.GetMidiAt(stringIndex, fret)) { Style = plain ? null : _exploreStyle };
        var step = new PhraseStep(CurrentDuration, [note], Technique: _exploreTechnique.IsNone || fret == 0 ? null : _exploreTechnique);
        var tempo = (int)Bpm;
        var seconds = step.Duration.ToMilliseconds(tempo) / 1000.0;
        Sounding = new SoundingString([(stringIndex, fret)], ++_pluckSerial, step.Technique,
            _exploreStyle.Staccato ? seconds / 2 : plain || _exploreStyle.LetRing ? Math.Max(seconds, 1.2) : seconds);
        Play(new Phrase([step], tempo, _phrase.BeatsPerBar));
    }
}
