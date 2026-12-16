using System.Collections.ObjectModel;
using Everpoint.App.Localization;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>Which notes of the selected step the playing styles and bends are for: all of them, or one string's.</summary>
public sealed partial class MainViewModel
{
    private int _selectedString = -1;
    private System.Windows.Input.ICommand? _selectNoteCommand;

    /// <summary>The chosen note's string in the selected step; −1 = all its notes.</summary>
    public int SelectedString
    {
        get => _selectedString;
        set
        {
            if (value == _selectedString) return;
            _selectedString = value;
            OnTechniqueChanged();
        }
    }

    private bool IsChosen(VoicingNote note) => _selectedString < 0 || note.StringIndex == _selectedString;

    /// <summary>"All notes" and, for a chord, each of them from the thickest string: "A 7", "D 9".</summary>
    public ObservableCollection<Choice> NoteTargets { get; } = [new(-1, Strings.Notes_All, Strings.Tip_NotesAll)];

    /// <summary>The same list changed in place, and only where it differs: the picker keeps what is chosen in it.</summary>
    private void UpdateNoteTargets()
    {
        var notes = !Exploring && HasSelectedStep && _phrase.Steps[SelectedStep] is { Tied: false, Notes.Count: > 1 } step ? step.Notes : [];
        var names = OpenStringNames;
        var targets = notes.OrderBy(n => n.StringIndex).Select(n =>
        {
            var name = n.StringIndex < names.Count ? names[n.StringIndex] : "";
            if (n.StringIndex == names.Count - 1 && name == names[0]) name = name.ToLowerInvariant(); // E and e
            return new Choice(n.StringIndex, $"{name} {n.Fret}", string.Format(Strings.Tip_NoteTarget, names.Count - n.StringIndex, n.Fret));
        }).ToList();
        if (targets.SequenceEqual(NoteTargets.Skip(1))) return;
        while (NoteTargets.Count > 1) NoteTargets.RemoveAt(NoteTargets.Count - 1);
        foreach (var target in targets) NoteTargets.Add(target);
    }

    public Choice? SelectedNoteTarget
    {
        get => NoteTargets.FirstOrDefault(t => (int)t.Value == _selectedString) ?? NoteTargets[0];
        set { if (value is not null && NoteTargets.Contains(value)) SelectedString = (int)value.Value; }
    }

    /// <summary>A click on a fret number in the tab strip: that step, and only that note of it; once more — all of them again.</summary>
    public System.Windows.Input.ICommand SelectNoteCommand => _selectNoteCommand ??= new RelayCommand(p =>
    {
        if (p is not ValueTuple<int, int> (var step, var stringIndex) || step < 0 || step >= _phrase.Steps.Count) return;
        var again = step == SelectedStep && stringIndex == _selectedString;
        SelectStep(step);
        if (!again && _phrase.Steps[step].Notes.Any(n => n.StringIndex == stringIndex)) SelectedString = stringIndex;
    });

    private void OnNoteTargetsChanged()
    {
        UpdateNoteTargets();
        OnPropertyChanged(nameof(SelectedNoteTarget));
        OnPropertyChanged(nameof(SelectedString));
    }
}
