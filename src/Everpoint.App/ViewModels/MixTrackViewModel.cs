namespace Everpoint.App.ViewModels;

/// <summary>One track of an opened song in the play-along menu: heard or not.</summary>
public sealed class MixTrackViewModel : ViewModelBase
{
    private readonly MainViewModel _owner;

    internal MixTrackViewModel(MainViewModel owner, int index, string name, bool isMine)
    {
        _owner = owner;
        (Index, Name, IsMine) = (index, name, isMine);
    }

    public int Index { get; }
    public string Name { get; }

    /// <summary>The track on the neck: leaving it out is the backing track (you play it).</summary>
    public bool IsMine { get; }

    public bool IsHeard
    {
        get => _owner.IsTrackHeard(this);
        set { if (value != IsHeard) _owner.SetTrackHeard(this, value); }
    }

    internal void Refresh() => OnPropertyChanged(nameof(IsHeard));
}
