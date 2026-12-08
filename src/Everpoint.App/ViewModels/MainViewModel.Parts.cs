using System.Windows.Input;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>Getting around a song: its parts (Intro, Chorus…) as buttons, and the tab strip opening where the track starts.</summary>
public partial class MainViewModel
{
    private ICommand? _goToPartCommand;

    /// <summary>The parts named in the file, each with the step it starts on (Value).</summary>
    public IReadOnlyList<Choice> SongParts =>
        PartStarts(_phrase).Select(p => new Choice(p.Step, p.Name, "")).ToList();

    public bool HasSongParts => _song is not null && SongParts.Count > 0;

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
