namespace Everpoint.App.ViewModels;

/// <summary>One track of an opened song in the play-along menu: how loud, soloed, muted.</summary>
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

    /// <summary>Heard in the end: soloed, or nobody soloed and this one not muted.</summary>
    public bool IsHeard
    {
        get => _owner.IsTrackHeard(this);
        set { if (value != IsHeard) _owner.SetTrackHeard(this, value); }
    }

    /// <summary>Solo: only the soloed tracks are heard, all the others are muted.</summary>
    public bool IsSolo
    {
        get => _owner.IsTrackSolo(this);
        set { if (value != IsSolo) _owner.SetTrackSolo(this, value); }
    }

    /// <summary>Mute: this one is silent.</summary>
    public bool IsMuted
    {
        get => _owner.IsTrackMuted(this);
        set { if (value != IsMuted) _owner.SetTrackMuted(this, value); }
    }

    /// <summary>How loud, 0 to 2 (1 as the song is balanced).</summary>
    public double Volume
    {
        get => _owner.TrackVolume(this);
        set
        {
            if (Math.Abs(value - Volume) < 1e-3) return;
            _owner.SetTrackVolume(this, value);
            OnPropertyChanged(nameof(VolumeText));
        }
    }

    /// <summary>The level in decibels against the song's own balance: "+1.5 dB", "0.0 dB", "−6.0 dB", "−∞ dB".</summary>
    public string VolumeText => Decibels(Volume);

    public static string Decibels(double gain)
    {
        if (gain <= 0.001) return "−∞ dB";
        var db = Math.Round(20 * Math.Log10(gain), 1);
        if (Math.Abs(db) < 0.05) db = 0;
        var number = Math.Abs(db).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);
        return db > 0 ? $"+{number} dB" : db < 0 ? $"−{number} dB" : $"{number} dB";
    }

    /// <summary>Silent by someone else's solo: drawn dimmed.</summary>
    public bool IsSilenced => !IsHeard;

    internal void Refresh()
    {
        OnPropertyChanged(nameof(IsHeard));
        OnPropertyChanged(nameof(IsSolo));
        OnPropertyChanged(nameof(IsMuted));
        OnPropertyChanged(nameof(IsSilenced));
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(VolumeText));
    }
}
