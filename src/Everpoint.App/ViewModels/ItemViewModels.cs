using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>One of the 12 root-note buttons.</summary>
public sealed class NoteButtonViewModel(int pitchClass) : ViewModelBase
{
    private bool _isSelected;

    public int PitchClass { get; } = pitchClass;
    public string Label { get; } = NoteNames.ToName(pitchClass);

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }
}

/// <summary>An item in a list of choices (chord quality, scale type, interval size).</summary>
public sealed record Choice(object Value, string Label, string Hint);

/// <summary>A toggleable chord-extension chip ("7", "maj7", "9" …).</summary>
public sealed class ExtensionChipViewModel(ChordExtension extension, Action<ExtensionChipViewModel> onToggled) : ViewModelBase
{
    private bool _isChecked;

    public ChordExtension Extension { get; } = extension;
    public string Label { get; } = extension.Symbol();
    public string Hint { get; } = extension.Mood();

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetField(ref _isChecked, value)) onToggled(this);
        }
    }

    /// <summary>Changes the state without notifying the owner (used to undo a rejected toggle).</summary>
    public void Reset(bool value)
    {
        _isChecked = value;
        OnPropertyChanged(nameof(IsChecked));
    }
}

/// <summary>An entry in the sidebar's mode list.</summary>
public sealed record ModeItem(string Label, string Glyph);
