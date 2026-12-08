using Avalonia.Threading;
using Everpoint.App.Controls;
using Everpoint.Core.Model;
using Everpoint.Core.Services;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Chord and custom chord: ▶ can play the chord as an arpeggio (thick → thin, or reversed), once or looped
/// seamlessly at its own tempo; every string lights up as it sounds.
/// </summary>
public partial class MainViewModel
{
    private bool _isArpeggio, _isArpeggioReversed, _isArpeggioLooped;
    private int _arpeggioBpm = 120;
    private bool _arpeggioPlaying;
    private DispatcherTimer? _arpeggioTimer;
    private Phrase? _arpeggio;
    private int _arpeggioStep = -1;

    public bool IsArpeggioAvailable => IsChordMode || IsVoicingMode;

    public bool IsArpeggio
    {
        get => _isArpeggio;
        set
        {
            if (!SetField(ref _isArpeggio, value)) return;
            OnPropertyChanged(nameof(ArpeggioTempoOpacity));
            if (!value) StopArpeggio();
        }
    }

    /// <summary>From the thinnest string to the thickest.</summary>
    public bool IsArpeggioReversed
    {
        get => _isArpeggioReversed;
        set { if (SetField(ref _isArpeggioReversed, value)) UpdateArpeggio(); }
    }

    /// <summary>Round and round without a gap until ▶ is pressed again.</summary>
    public bool IsArpeggioLooped
    {
        get => _isArpeggioLooped;
        set
        {
            if (!SetField(ref _isArpeggioLooped, value)) return;
            if (!value) StopArpeggio();
        }
    }

    /// <summary>Tempo of the arpeggio: one string per eighth note.</summary>
    public int ArpeggioBpm
    {
        get => _arpeggioBpm;
        set
        {
            if (!SetField(ref _arpeggioBpm, Math.Clamp(value, 40, 240))) return;
            OnPropertyChanged(nameof(ArpeggioBpmText));
            UpdateArpeggio();
        }
    }

    public string ArpeggioBpmText => $"{ArpeggioBpm} BPM";
    public double ArpeggioTempoOpacity => IsArpeggio ? 1 : 0.4;

    public bool IsArpeggioPlaying => _arpeggioPlaying;

    /// <summary>▶ in Chord / Custom chord with Arpeggio on. Returns false when it isn't an arpeggio.</summary>
    private bool PlayArpeggio()
    {
        if (!IsArpeggio || !IsArpeggioAvailable || _sound is null) return false;
        if (_arpeggioPlaying) { StopArpeggio(); return true; } // ▶ again stops a looped arpeggio
        var route = NeckRoute.Arpeggio(Board, Current, ShownPositions(), IsArpeggioReversed, ArpeggioBpm);
        if (route.IsEmpty) return false;
        if (!IsArpeggioLooped)
        {
            Play(route);
            _ = LightRouteAsync(route);
            return true;
        }
        _arpeggio = route;
        _arpeggioStep = -1;
        _sound.SetBacking(null);
        _ = _sound.PlayPhraseAsync(route, loop: true);
        SetArpeggioPlaying(true);
        _arpeggioTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) => FollowArpeggio());
        _arpeggioTimer.Start();
        return true;
    }

    /// <summary>The chord, direction or tempo changed while it loops: carry on with the new one, no gap.</summary>
    private void UpdateArpeggio()
    {
        if (!_arpeggioPlaying || _sound is null) return;
        if (!IsArpeggioAvailable) { StopArpeggio(); return; }
        var route = NeckRoute.Arpeggio(Board, Current, ShownPositions(), IsArpeggioReversed, ArpeggioBpm);
        if (route.IsEmpty) { StopArpeggio(); return; }
        _arpeggio = route;
        _ = _sound.ChangePhraseAsync(route, loop: true, paused: false, clicks: null);
    }

    private void StopArpeggio()
    {
        if (!_arpeggioPlaying) return;
        _arpeggioTimer?.Stop();
        _sound?.StopPhrase();
        _arpeggio = null;
        SetArpeggioPlaying(false);
    }

    private void SetArpeggioPlaying(bool playing)
    {
        _arpeggioPlaying = playing;
        OnPropertyChanged(nameof(IsArpeggioPlaying));
        OnPropertyChanged(nameof(PlayButtonText));
    }

    /// <summary>Lights the strings of this pass up to the one sounding now (they all keep ringing).</summary>
    private void FollowArpeggio()
    {
        if (_arpeggio is not { } route || _sound?.PhrasePositionWhole is not { } whole) return;
        var starts = route.StepStarts();
        var index = Math.Max(0, starts.Count(s => s <= whole % route.Length + 1e-9) - 1);
        if (index == _arpeggioStep) return;
        _arpeggioStep = index;
        var strings = route.Steps.Take(index + 1).Select(s => (s.Notes[0].StringIndex, s.Notes[0].Fret)).ToList();
        var left = route.SecondsAt(route.Length) - route.SecondsAt(starts[index]);
        Sounding = new SoundingString(strings, ++_pluckSerial, null, left);
    }
}
