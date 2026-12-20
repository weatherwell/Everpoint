using System.Windows.Input;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>Getting around a song: its parts (Intro, Chorus…) as buttons, and the tab strip opening where the track starts.</summary>
public partial class MainViewModel
{
    private ICommand? _goToPartCommand;

    private Phrase? _partsOf;
    private IReadOnlyList<Choice> _parts = [];

    /// <summary>The parts named in the file, each with the step it starts on (Value).</summary>
    public IReadOnlyList<Choice> SongParts
    {
        get
        {
            if (!ReferenceEquals(_partsOf, _phrase))
            {
                _partsOf = _phrase;
                _parts = PartStarts(_phrase).Select(p => new Choice(p.Step, p.Name, "")).ToList();
            }
            return _parts;
        }
    }

    private Choice? _shownPart;

    /// <summary>
    /// The part being played (or, when stopped, the one with the selected step): highlighted in the row of parts.
    /// Picking another one there jumps to it.
    /// </summary>
    public Choice? CurrentPart
    {
        get
        {
            var at = PlayingStep >= 0 ? PlayingStep : SelectedStep;
            return at < 0 ? null : SongParts.LastOrDefault(p => (int)p.Value <= at);
        }
        set
        {
            if (value is null || ReferenceEquals(value, CurrentPart)) return;
            GoToPartCommand.Execute(value.Value);
        }
    }

    // ---- The song as one line in the playback bar (Play) ----

    /// <summary>The step the song line shows: the one playing, or the selected one.</summary>
    private int SongStep => PlayingStep >= 0 ? PlayingStep : Math.Max(0, SelectedStep);

    private double SongTimeOf(int step)
    {
        var starts = _phrase.StepStarts();
        return starts.Count == 0 || _phrase.Length <= 0 ? 0 : starts[Math.Clamp(step, 0, starts.Count - 1)] / _phrase.Length;
    }

    /// <summary>How far in the song, 0 to 1.</summary>
    public double SongPosition => SongTimeOf(SongStep);

    /// <summary>Where the song's parts start on its line, 0 to 1.</summary>
    public IReadOnlyList<double> SongPartMarks => SongParts.Select(p => SongTimeOf((int)p.Value)).ToList();

    /// <summary>"Bar 54 / 242": the bar the song line is at.</summary>
    public string SongBarText
    {
        get
        {
            var bars = _phrase.Bars is { Count: > 0 } own ? own.Count : (int)Math.Ceiling(_phrase.Length / Math.Max(0.25, _phrase.BarLength) - 1e-9);
            if (bars <= 0) return "";
            var t = _phrase.StepStarts() is { Count: > 0 } s ? s[Math.Clamp(SongStep, 0, s.Count - 1)] : 0;
            var starts = _phrase.BarStarts(_phrase.Length + 1);
            var bar = 0;
            while (bar + 1 < starts.Count && starts[bar + 1] <= t + 1e-9) bar++;
            return string.Format(Localization.Strings.Song_Bar, Math.Min(bar + 1, bars), bars);
        }
    }

    /// <summary>A place on the song line clicked: the step there selected (playback goes on from it), the sheet brought to it.</summary>
    public ICommand SeekSongCommand => _seekSongCommand ??= new RelayCommand(p =>
    {
        if (p is not double f || _phrase.Steps.Count == 0) return;
        var target = f * _phrase.Length;
        var starts = _phrase.StepStarts();
        var step = 0;
        while (step + 1 < starts.Count && starts[step + 1] <= target + 1e-9) step++;
        GoToPartCommand.Execute(step);
    });
    private ICommand? _seekSongCommand;

    private void OnCurrentPartChanged()
    {
        OnPropertyChanged(nameof(SongPosition));
        OnPropertyChanged(nameof(SongBarText));
        var part = CurrentPart;
        if (ReferenceEquals(part, _shownPart)) return;
        _shownPart = part;
        OnPropertyChanged(nameof(CurrentPart));
    }

    public bool HasSongParts => SongParts.Count > 0;

    /// <summary>Clicking a part: select its first step (playback jumps there) and put it at the left of the tab strip.</summary>
    public ICommand GoToPartCommand => _goToPartCommand ??= new RelayCommand(p =>
    {
        if (p is not int step || step < 0 || step >= _phrase.Steps.Count) return;
        SelectStepCommand.Execute(step);
        ScrollLaneTo(step);
    });

    /// <summary>The step the tab strip should show at its left edge (−1: leave it where it is).</summary>
    public int LaneAnchor
    {
        get => _laneAnchor;
        private set => SetField(ref _laneAnchor, value);
    }

    private int _laneAnchor = -1;

    private void ScrollLaneTo(int step)
    {
        LaneAnchor = -1; // the same step again still scrolls
        LaneAnchor = step;
    }

    /// <summary>A track that comes in later (whole bars of rest first): the tab strip opens at its first bar with notes.</summary>
    private void RevealFirstNotes()
    {
        if (FirstPlayedBarStep(_phrase) is { } step and > 0) ScrollLaneTo(step);
        else ScrollLaneTo(0);
    }

    /// <summary>The first step of the first bar that has a note in it; null when there are none.</summary>
    public static int? FirstPlayedBarStep(Phrase phrase)
    {
        var starts = phrase.StepStarts();
        var first = Enumerable.Range(0, phrase.Steps.Count).FirstOrDefault(i => !phrase.Steps[i].IsRest, -1);
        if (first < 0) return null;
        var bar = phrase.BarStarts(phrase.Length + 1).LastOrDefault(b => b <= starts[first] + 1e-9);
        return Enumerable.Range(0, phrase.Steps.Count).First(i => starts[i] >= bar - 1e-9);
    }

    /// <summary>Where each named part starts, as a step index.</summary>
    public static IReadOnlyList<(int Step, string Name)> PartStarts(Phrase phrase)
    {
        if (phrase.Bars is not { } bars || phrase.Steps.Count == 0) return [];
        var starts = phrase.StepStarts();
        var list = new List<(int, string)>();
        var t = 0.0;
        foreach (var b in bars)
        {
            if (b.Section is { } name)
            {
                var step = Array.FindIndex(starts.ToArray(), s => s >= t - 1e-9);
                if (step >= 0 && step < phrase.Steps.Count) list.Add((step, name));
            }
            t += b.Length;
        }
        return list;
    }
}
