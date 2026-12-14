using Everpoint.App.Controls;
using Avalonia.Interactivity;
using Everpoint.App.Localization;
using Everpoint.Core.Import;

namespace Everpoint.App.Views;

/// <summary>A row in the track list; only six-string guitar tracks can be opened for now.</summary>
public sealed record TrackItem(GpTrack Track)
{
    public string Name => Track.Name;
    public bool CanOpen => Track.IsSixStringGuitar;
    public double Opacity => CanOpen ? 1 : 0.4;
    public string Details => CanOpen
        ? $"{Track.InstrumentType} · {(Track.IsStandardTuning ? Strings.Import_StandardTuning : Strings.Import_OtherTuning)}"
        : $"{Track.InstrumentType} · {Strings.Import_NotSupported}";
}

public partial class TrackPickerPanel : DialogPanel
{
    public TrackPickerPanel() => InitializeComponent();

    public TrackPickerPanel(string songTitle, IReadOnlyList<GpTrack> tracks) : this()
    {
        DialogTitle = Strings.Import_PickTrack;
        SongTitle = songTitle;
        Items = tracks.Select(t => new TrackItem(t)).ToList();
        DataContext = this;
    }

    public override void OnShown() => List.SelectedItem = Items.FirstOrDefault(i => i.CanOpen);

    public string SongTitle { get; } = "";
    public IReadOnlyList<TrackItem> Items { get; } = [];

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is TrackItem { CanOpen: true } item) Close(item.Track.Index);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
