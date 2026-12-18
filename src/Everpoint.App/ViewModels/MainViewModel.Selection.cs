using System.Windows.Input;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Several steps selected at once: dragged over in the tab strip (or shift-clicked, or all with ⌘A). The selected step is
/// where the drag began, the other end where it is now. Styles, bends and lengths then change on all of them, Loop goes
/// round exactly them, Copy takes them and Delete removes them.
/// </summary>
public sealed partial class MainViewModel
{
    private int _selectionEnd = -1;

    public bool IsMultiSelected => HasSelectedStep && _selectionEnd >= 0 && _selectionEnd < _phrase.Steps.Count && _selectionEnd != SelectedStep;
    public int SelectionFirst => IsMultiSelected ? Math.Min(SelectedStep, _selectionEnd) : SelectedStep;
    public int SelectionLast => IsMultiSelected ? Math.Max(SelectedStep, _selectionEnd) : SelectedStep;

    /// <summary>For the tab strip: the selection's other end, or −1.</summary>
    public int SelectionEnd => IsMultiSelected ? _selectionEnd : -1;

    /// <summary>Every selected step's index (one, or none).</summary>
    private IEnumerable<int> SelectedSteps => HasSelectedStep ? Enumerable.Range(SelectionFirst, SelectionLast - SelectionFirst + 1) : [];

    /// <summary>Selected steps with notes of their own to play (not rests, not ties).</summary>
    private IEnumerable<int> StylableSteps => SelectedSteps.Where(i => _phrase.Steps[i] is { IsRest: false, Tied: false });

    /// <summary>Styles that can go on one note only (slides, harmonics, legato) need a single step.</summary>
    public bool CanStyleOne => CanStyle && !IsMultiSelected;

    public ICommand ExtendSelectionCommand => _extendSelectionCommand ??= new RelayCommand(p => { if (p is int i) ExtendSelection(i); });
    public ICommand SelectAllStepsCommand => _selectAllCommand ??= new RelayCommand(() =>
    {
        if (_mode != BuildMode.Phrase || Exploring || _isTechnique || _phrase.Steps.Count < 2) return;
        SelectStep(0);
        ExtendSelection(_phrase.Steps.Count - 1);
    });
    private ICommand? _extendSelectionCommand, _selectAllCommand;

    /// <summary>The selection now reaches from the selected step to this one.</summary>
    private void ExtendSelection(int index)
    {
        if (_mode != BuildMode.Phrase || Exploring || index < 0 || index >= _phrase.Steps.Count) return;
        if (!HasSelectedStep) { SelectStep(index); return; }
        var end = index == SelectedStep ? -1 : index;
        if (end == _selectionEnd) return;
        _selectionEnd = end;
        _selectedString = -1; // all the notes of all of them
        OnSelectionChanged();
    }

    private void ClearSelection()
    {
        if (_selectionEnd < 0) return;
        _selectionEnd = -1;
        OnSelectionChanged();
    }

    private void OnSelectionChanged()
    {
        foreach (var name in new[] { nameof(IsMultiSelected), nameof(SelectionEnd), nameof(SelectionFirst), nameof(SelectionLast), nameof(CanCopySteps), nameof(CanStyleOne),
            nameof(CanTie), nameof(IsTied) })
            OnPropertyChanged(name);
        OnTechniqueChanged();
    }

    /// <summary>A change to the notes of every stylable selected step, as one undoable edit.</summary>
    private void ChangeSelectedSteps(Func<PhraseStep, PhraseStep> change)
    {
        var phrase = _phrase;
        foreach (var i in StylableSteps.ToList()) phrase = phrase.Replace(i, change(phrase.Steps[i]));
        if (!ReferenceEquals(phrase, _phrase)) SetPhrase(phrase, SelectedStep);
    }
}
