using System.Windows.Input;
using Everpoint.App.Localization;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Copying a part of the tab and putting it in again elsewhere, for the riffs and bars that repeat.
/// The part is the selected steps (dragged over in the tab strip), or the loop's, or else the selected step.
/// </summary>
public sealed partial class MainViewModel
{
    private IReadOnlyList<PhraseStep>? _copied;

    public ICommand CopyStepsCommand => _copyStepsCommand ??= new RelayCommand(CopySteps);
    public ICommand PasteStepsCommand => _pasteStepsCommand ??= new RelayCommand(PasteSteps);
    private ICommand? _copyStepsCommand, _pasteStepsCommand;

    public bool CanCopySteps => HasRange || HasSelectedStep;
    public bool CanPasteSteps => _copied is { Count: > 0 };

    private void CopySteps()
    {
        if (_mode != BuildMode.Phrase || Exploring || _isTechnique || !CanCopySteps) return;
        var (first, last) = IsMultiSelected ? (SelectionFirst, SelectionLast) : HasRange ? (RangeStart, RangeEnd) : (SelectedStep, SelectedStep);
        _copied = [.. _phrase.Steps.Skip(first).Take(last - first + 1)];
        OnPropertyChanged(nameof(CanPasteSteps));
        Status = string.Format(Strings.Status_Copied, _copied.Count);
    }

    /// <summary>Right after the part copied from while it is still picked (the repeat it most likely is), else after the selected step.</summary>
    private void PasteSteps()
    {
        if (_mode != BuildMode.Phrase || Exploring || _isTechnique || IsPlayView || _copied is not { Count: > 0 } copied) return;
        var at = IsMultiSelected ? SelectionLast + 1 : HasRange ? RangeEnd + 1 : HasSelectedStep ? SelectedStep + 1 : _phrase.Steps.Count;
        SetPhrase(_phrase.InsertRange(at, copied), at + copied.Count - 1);
        Status = string.Format(Strings.Status_Pasted, copied.Count);
    }
}
