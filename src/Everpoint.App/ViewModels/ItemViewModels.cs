using Avalonia.Media;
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
public sealed record ModeItem(string Label);

/// <summary>One of the five dot colours (root, third, fifth, seventh, other) in the settings menu.</summary>
public sealed class ColorSlotViewModel(DegreeRole role, string label, Color color) : ViewModelBase
{
    private Color _color = color;
    private bool _isSelected;

    public DegreeRole Role { get; } = role;
    public string Label { get; } = label;

    public Color Color
    {
        get => _color;
        set { if (SetField(ref _color, value)) OnPropertyChanged(nameof(Brush)); }
    }

    public IBrush Brush => new SolidColorBrush(Color);

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }
}

/// <summary>A colour in the palette under the slots.</summary>
public sealed record PaletteColor(Color Color)
{
    public IBrush Brush { get; } = new SolidColorBrush(Color);
}

/// <summary>A shape in the picker ("1"…"7", "6th string" …).</summary>
public sealed record ShapeChoice(FretboardShape Shape)
{
    public string Label => Shape.Label;
    public string Hint => Shape.Hint;
}

/// <summary>One string in the tuning editor: its note and how far it is from standard.</summary>
public sealed record TuningStringViewModel(int StringIndex, string Note, int Offset)
{
    /// <summary>Guitarists' number: 6 = thickest.</summary>
    public string Number => (6 - StringIndex).ToString();
    public string OffsetText => Offset == 0 ? "" : Offset > 0 ? $"+{Offset}" : Offset.ToString();
}
