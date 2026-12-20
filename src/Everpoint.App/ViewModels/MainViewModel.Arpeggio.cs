using Avalonia.Threading;
using Everpoint.App.Controls;
using Everpoint.App.Localization;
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
    private int _arpeggioStep = -1, _arpeggioStrings; // the step lit now, and how many of its strings the strum has reached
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

    /// <summary>Round and round without a gap until ■ is pressed.</summary>
    public bool IsArpeggioLooped
    {
        get => _isArpeggioLooped;
        set
        {
            if (!SetField(ref _isArpeggioLooped, value)) return;
            if (value) UpdateArpeggio(sameNotes: true);
            else StopArpeggio();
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
            UpdateArpeggio(sameNotes: true);
        }
    }

    public string ArpeggioBpmText => $"{ArpeggioBpm} BPM";

    public bool IsArpeggioPlaying => _arpeggioPlaying;

    private Phrase TheoryRoute() =>
        NeckRoute.ForTheory(Board, Current, ShownPositions(), IsArpeggio, IsArpeggioReversed, IsArpeggioLooped, ArpeggioBpm);

    /// <summary>
    /// ▶ in Theory, once or looped: the button is ■ while it sounds and resets it. Returns false when there is nothing
    /// to play note by note (or only the system player to play it once, which can't tell where it is).
    /// </summary>
    private bool PlayTheory()
    {
        if (_arpeggioPlaying) { StopArpeggio(); return true; }
        if (_sound is null || !IsArpeggioLooped && !_sound.IsLowLatency) return false;
        var route = TheoryRoute();
        if (route.IsEmpty) return false;
        _routeSerial++; // the lights of something played just before
        _arpeggio = route;
        (_arpeggioStep, _arpeggioStrings, _arpeggioWhole) = (-1, 0, 0);
        _sound.SetBacking(null);
        // the theory is always heard from the strings, also when the song has its video: the editor's song is let go
        // (paused, it would wait in a sound that is no longer there), and the next start in the editor finds its video again
        if (PhraseState != PlayState.Stopped) StopPhrase();
        _videoSound?.SetVideo(null);
        SetArpeggioPlaying(true);
        _ = StartTheoryAsync(route);
        return true;
    }

    private async Task StartTheoryAsync(Phrase route)
    {
        try { await _sound!.PlayPhraseAsync(route, IsArpeggioLooped); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Sound playback failed", ex);
            Status = Strings.Error_Sound;
            StopArpeggio();
            return;
        }
        if (!_arpeggioPlaying) return; // stopped meanwhile
        _arpeggioTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) => FollowArpeggio());
        _arpeggioTimer.Start();
    }

    /// <summary>
    /// The notes, direction or tempo changed while it plays: a loop carries on with the new one, no gap. Played once,
    /// it only follows the tempo; with other notes it is over, the next ▶ plays them from the start.
    /// </summary>
    private void UpdateArpeggio(bool sameNotes = false)
    {
        if (!_arpeggioPlaying || _sound is null) return;
        if (IsPhraseMode || !IsArpeggioLooped && !sameNotes) { StopArpeggio(); return; }
        var route = TheoryRoute();
        if (route.IsEmpty) { StopArpeggio(); return; }
        _arpeggio = route;
        _ = _sound.ChangePhraseAsync(route, IsArpeggioLooped, paused: false, clicks: null);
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
        if (_arpeggio is not { } route || _sound is null) return;
        if (!IsArpeggioLooped && !_sound.IsPhrasePlaying) { StopArpeggio(); return; } // rung out
        if (_sound.PictureWhole is not { } whole) return;
        if (!IsArpeggioLooped && whole >= route.Length - 1e-9) return; // the last notes ring on
        var starts = route.StepStarts();
        whole %= route.Length;
        var index = Math.Max(0, starts.Count(s => s <= whole + 1e-9) - 1);
        var again = whole < _arpeggioWhole; // a new pass
        _arpeggioWhole = whole;
        // a chord lights up as it is strummed, string after string
        var since = route.SecondsAt(whole) - route.SecondsAt(starts[index]);
        var reached = Math.Min(route.Steps[index].Notes.Count, 1 + (int)(since * 1000 / WaveRenderer.StrumMs));
        if (index == _arpeggioStep && reached == _arpeggioStrings && !again) return;
        (_arpeggioStep, _arpeggioStrings) = (index, reached);
        var before = Current is Scale ? [] : route.Steps.Take(index).SelectMany(s => s.Notes);
        var strings = before.Concat(route.Steps[index].Strummed.Take(reached)).Select(n => (n.StringIndex, n.Fret)).ToList();
        var left = route.SecondsAt(route.Length) - route.SecondsAt(whole);
        Sounding = new SoundingString(strings, ++_pluckSerial, NoteSeconds: left);
    }
}
