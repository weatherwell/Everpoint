using Avalonia.Threading;
using Everpoint.App.Controls;
using Everpoint.Core.Model;
using Everpoint.Core.Services;

namespace Everpoint.App.ViewModels;

/// <summary>
/// How ▶ plays in Theory: all notes at once or as an arpeggio, reversed, once or looped seamlessly, at its own tempo;
/// every string lights up as it sounds.
/// </summary>
public partial class MainViewModel
{
    private bool _isArpeggio, _isArpeggioReversed, _isArpeggioLooped;
    private int _arpeggioBpm = 120;
    private bool _arpeggioPlaying;
    private DispatcherTimer? _arpeggioTimer;
    private Phrase? _arpeggio;
    private int _arpeggioStep = -1;
    private double _arpeggioWhole;

    /// <summary>A scale is played note by note anyway; a single note has nothing to spread.</summary>
    public bool CanArpeggiate => !IsScaleMode && !IsNoteMode;
    public bool CanReverse => !IsNoteMode;

    public bool IsArpeggio
    {
        get => _isArpeggio;
        set
        {
            if (!SetField(ref _isArpeggio, value)) return;
            UpdateArpeggio();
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

    public bool IsArpeggioPlaying => _arpeggioPlaying;

    private Phrase TheoryRoute() =>
        NeckRoute.ForTheory(Board, Current, ShownPositions(), IsArpeggio, IsArpeggioReversed, IsArpeggioLooped, ArpeggioBpm);

    /// <summary>▶ in Theory with Loop on. Returns false when it isn't.</summary>
    private bool PlayLooped()
    {
        if (!IsArpeggioLooped || _sound is null) return false;
        if (_arpeggioPlaying) { StopArpeggio(); return true; } // ▶ again stops it
        var route = TheoryRoute();
        if (route.IsEmpty) return false;
        _routeSerial++; // the lights of something played just before
        _arpeggio = route;
        (_arpeggioStep, _arpeggioWhole) = (-1, 0);
        _sound.SetBacking(null);
        _ = _sound.PlayPhraseAsync(route, loop: true);
        SetArpeggioPlaying(true);
        _arpeggioTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) => FollowArpeggio());
        _arpeggioTimer.Start();
        return true;
    }

    /// <summary>The notes, direction or tempo changed while it loops: carry on with the new one, no gap.</summary>
    private void UpdateArpeggio()
    {
        if (!_arpeggioPlaying || _sound is null) return;
        if (IsPhraseMode) { StopArpeggio(); return; }
        var route = TheoryRoute();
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

    /// <summary>Lights what sounds now: a scale's note, or the strings of this pass so far (they all keep ringing).</summary>
    private void FollowArpeggio()
    {
        if (_arpeggio is not { } route || _sound?.PhrasePositionWhole is not { } whole) return;
        var starts = route.StepStarts();
        whole %= route.Length;
        var index = Math.Max(0, starts.Count(s => s <= whole + 1e-9) - 1);
        var again = whole < _arpeggioWhole; // a new pass
        _arpeggioWhole = whole;
        if (index == _arpeggioStep && !again) return;
        _arpeggioStep = index;
        var sounding = Current is Scale ? route.Steps.Skip(index).Take(1) : route.Steps.Take(index + 1);
        var strings = sounding.SelectMany(s => s.Notes).Select(n => (n.StringIndex, n.Fret)).ToList();
        var left = route.SecondsAt(route.Length) - route.SecondsAt(starts[index]);
        Sounding = new SoundingString(strings, ++_pluckSerial, null, left);
    }
}
