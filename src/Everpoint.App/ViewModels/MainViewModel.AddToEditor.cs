using System.Windows.Input;
using Everpoint.App.Localization;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>Theory → editor: what is shown becomes a new step (a scale: a step for every note) in the phrase being written.</summary>
public sealed partial class MainViewModel
{
    private int _lastStep = -1; // the step selected or played last, whichever came later: new ones go after it

    private ICommand? _addToEditorCommand;
    public ICommand AddToEditorCommand => _addToEditorCommand ??= new RelayCommand(AddToEditor);

    public bool CanAddToEditor => Current is not Core.Model.Phrase && Current is not Voicing { IsEmpty: true };

    /// <summary>The button takes the whole row when it is alone in it.</summary>
    public int AddButtonSpan => CanEditAsVoicing ? 1 : 2;

    private void AddToEditor()
    {
        if (!CanAddToEditor) return;
        var added = NeckRoute.StepsFor(Board, Current, ShownPositions(), CurrentDuration, IsArpeggioReversed, IsArpeggio); // as the info panel plays it
        if (added.Count == 0) return;

        var at = _lastStep >= 0 && _lastStep < _phrase.Steps.Count ? _lastStep + 1 : _phrase.Steps.Count;
        while (at < _phrase.Steps.Count && _phrase.Steps[at].Tied) at++; // not between a note and the tie that holds it
        var phrase = _phrase;
        for (var i = 0; i < added.Count; i++) phrase = phrase.Insert(at + i, added[i]);
        var name = Current.Name;
        IsExploring = false; // Explore would show the phrase only faintly
        ModeIndex = (int)BuildMode.Phrase; // the editor opens, so the result is seen right away
        SetPhrase(phrase, at + added.Count - 1); // one undo takes it all back; the next one goes after it
        RevealFrets(added);
        Status = string.Format(Strings.Status_AddedToEditor, name, at + 1);
    }
}
