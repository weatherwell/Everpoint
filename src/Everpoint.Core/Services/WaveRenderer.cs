using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Sound;

namespace Everpoint.Core.Services;

/// <summary>
/// <see cref="IAudioPlayer"/> that doesn't make a sound itself but "records" what an element plays
/// into samples / a WAV file (16-bit mono PCM). The tone comes from an <see cref="Sound.Instrument"/>
/// (acoustic by default): a plucked string synthesised with the Karplus–Strong algorithm.
/// Notes are kept as separate "voices" until the end, so that a string played again can silence
/// its previous note, and notes that don't let ring stop after their length — like real strings.
/// Usage: <c>element.Play(renderer); var samples = renderer.ToSamples();</c>
/// </summary>
public sealed class WaveRenderer : IAudioPlayer
{
    public const int SampleRate = 44_100;

    /// <summary>Delay between strings when a chord is strummed.</summary>
    public const int StrumMs = 30;

    /// <summary>How quickly a damped note fades out (a hard cut would click).</summary>
    internal const int DampSamples = SampleRate * 12 / 1000;

    /// <summary>How long a note takes to die once its time is up and nothing else is played on its string: a finger lifted, not a cut.</summary>
    internal const double ReleaseSeconds = 0.09;
    private const int ReleaseSamples = (int)(SampleRate * ReleaseSeconds);

    /// <summary>How loud a note still is some samples after its end.</summary>
    internal static float Fading(long after, int fade)
    {
        var left = 1 - after / (float)fade;
        return left * left;
    }

    /// <summary>
    /// One note on the timeline. Its sound is made only when first needed (each note has its own random
    /// generator, so neither the order nor making it again matters): a stream can start in the middle of a song without
    /// synthesising everything before it.
    /// </summary>
    internal sealed class Voice(int start, Func<float[]> make, int stringIndex)
    {
        private float[]? _samples;
        public int Start { get; } = start;
        public float[] Samples => _samples ??= make();
        public bool IsMade => _samples is not null;
        /// <summary>Forgets the sound: needed again (a jump back), it is made again, exactly the same.</summary>
        public void Release() => _samples = null;
        public int StringIndex { get; } = stringIndex;
        /// <summary>Absolute sample where it is damped; int.MaxValue = rings out.</summary>
        public int End { get; set; } = int.MaxValue;
        /// <summary>How many samples it takes to die after <see cref="End"/>.</summary>
        public int Fade { get; set; } = DampSamples;
        /// <summary>The note it sounds, if it can go on into another one by a slide.</summary>
        public StringSound? Sound { get; init; }
    }

    /// <summary>
    /// What a plucked string is to sound like. Known completely only when the whole phrase has been read: a slide
    /// carries the same sound on to the next note, so it is synthesised from here as late as possible.
    /// </summary>
    internal sealed class StringSound(double frequency, int seed, Articulation? technique, double seconds, PluckOptions? options, int stringIndex)
    {
        public double Frequency { get; } = frequency;
        public PitchPath? Path { get; private set; }
        /// <summary>Slid away to nowhere, cut short or a harmonic: nothing can be reached from it by a slide.</summary>
        public bool IsOver { get; set; }
        /// <summary>Seconds after which it is damped (null = rings out).</summary>
        public double? StopsAt { get; set; }

        /// <summary>Where slides have brought it, in semitones from its own pitch.</summary>
        public double Semitones => Path?.Semitones ?? 0;

        public PitchPath Slide() => Path ??= new PitchPath(seconds, technique);

        public float[] Make(Instrument instrument)
        {
            var random = new Random(seed);
            var o = StopsAt is null && Path is null ? options : (options ?? PluckOptions.Normal) with { StopsAt = StopsAt, Path = Path };
            var samples = instrument.Pluck(Frequency, random, technique, Path?.Seconds ?? seconds, o, stringIndex);
            Path?.Shape(samples);
            return samples;
        }
    }

    private readonly List<Voice> _voices = [];
    private readonly List<(float[] Samples, int Start)> _overlays = []; // metronome clicks: not through the amp
    private readonly Dictionary<int, Voice> _ringing = []; // the latest note on each string
    private int _cursor; // where the next note starts, in samples
    private readonly Random _random;

    public WaveRenderer(int seed = 12345, Instrument? instrument = null)
    {
        _random = new Random(seed);
        Instrument = instrument ?? new SteelAcoustic();
    }

    public Instrument Instrument { get; }

    internal IReadOnlyList<Voice> Voices => _voices;
    internal IReadOnlyList<(float[] Samples, int Start)> Overlays => _overlays;
    /// <summary>Length of the timeline in samples (where a loop starts again).</summary>
    public int TimelineSamples => _cursor;

    /// <summary>Length of the timeline (without ringing tails), in milliseconds.</summary>
    public int DurationMs => (int)(_cursor * 1000L / SampleRate);

    public void PlayTone(double frequency, int durationMs)
    {
        var seed = _random.Next();
        Add(() => Instrument.Pluck(frequency, new Random(seed)), _cursor, -1);
        _cursor += ToSamples(durationMs);
    }

    public void PlayTone(double frequency, int durationMs, Articulation articulation)
    {
        var seed = _random.Next();
        Add(() => Instrument.Pluck(frequency, new Random(seed), articulation, durationMs / 1000.0), _cursor, -1);
        _cursor += ToSamples(durationMs);
    }

    public void PlayTogether(IEnumerable<double> frequencies, int durationMs) =>
        PlayTogether(frequencies, durationMs, new Articulation());

    public void PlayTogether(IEnumerable<double> frequencies, int durationMs, Articulation articulation)
    {
        var offset = 0;
        foreach (var f in frequencies)
        {
            var seed = _random.Next();
            var frequency = f;
            Add(() => Instrument.Pluck(frequency, new Random(seed), articulation, durationMs / 1000.0), _cursor + offset, -1);
            offset += ToSamples(StrumMs);
        }
        _cursor += ToSamples(durationMs);
    }

    /// <summary>Notes of a tab step: one per string, each with how it is played.</summary>
    public void PlayNotes(IReadOnlyList<PlayedNote> notes, int durationMs)
    {
        var strum = notes.Count > 1 ? ToSamples(StrumMs) : 0;
        var offset = 0;
        foreach (var note in notes)
        {
            if (SlideOn(_cursor, note)) continue; // the hand moves the whole chord at once: no strum
            AddNote(_cursor + offset, note);
            offset += strum;
        }
        _cursor += ToSamples(durationMs);
    }

    /// <summary>
    /// A note at a moment of its own (seconds from the start) instead of after the previous one — for parts read
    /// from a score note by note, like the other tracks of a song. The timeline grows to include it.
    /// </summary>
    public void PlayAt(double seconds, PlayedNote note)
    {
        var start = (int)Math.Round(seconds * SampleRate);
        if (!SlideOn(start, note)) AddNote(start, note);
        _cursor = Math.Max(_cursor, start);
    }

    /// <summary>Makes the timeline at least this long (a part that must loop together with another one).</summary>
    public void ExtendTo(double seconds) => _cursor = Math.Max(_cursor, (int)Math.Round(seconds * SampleRate));

    private void AddNote(int start, PlayedNote note)
    {
        var style = note.Style;
        var seconds = note.HoldMs / 1000.0;

        var seed = _random.Next();
        if (style is { Dead: true })
        {
            var scale = style.Accent < 0 ? 0.5 : 1;
            var thump = Add(() => Instrument.Thump(new Random(seed), scale), start, note.StringIndex);
            if (!style.LetRing) Damp(thump, start, note);
            return;
        }

        // a harmonic is a whole number of the string's own vibration: the string is tuned so that this one is exactly in pitch
        var frequency = style is { IsHarmonic: true }
            ? note.Frequency * Math.Pow(2, style.HarmonicShift / 12.0) / Harmonics.Overtone(style)
            : note.Frequency;
        // "let ring" ends where the finger slides off the note
        var rings = style is { LetRing: true } && !LeavesToNowhere(note);
        var sound = new StringSound(frequency, seed, note.Technique, seconds, Options(style), note.StringIndex)
        {
            StopsAt = rings ? null : seconds * (style is { Staccato: true } ? 0.5 : 1.0), // tell the instrument: it needs no more
            IsOver = style is { PalmMute: true } or { Staccato: true } or { IsHarmonic: true },
        };
        if (style is { SlideFrom: not 0 })
        {
            // a shift slide: the note before glides here, then this one is picked; otherwise it comes out of nowhere
            var before = Ringing(start, note.StringIndex);
            if (before is { Sound: { } from } && Math.Abs(Semitones(from.Frequency, frequency) - from.Semitones + style.SlideFrom) < 0.5)
                from.Slide().GlideTo(Semitones(from.Frequency, frequency), (start - before.Start) / (double)SampleRate);
            else
                sound.Slide().EnterFrom(Math.Clamp(style.SlideFrom * 4 / 3, -5, 5));
        }
        if (LeavesToNowhere(note)) SlideAway(sound, style!);

        var voice = Add(() => sound.Make(Instrument), start, note.StringIndex, sound);
        if (!rings) Damp(voice, start, note);
    }

    /// <summary>A note stops after its length (staccato: half of it) unless it is marked "let ring".</summary>
    private static void Damp(Voice voice, int start, PlayedNote note)
    {
        var hold = ToSamples((int)(note.HoldMs * (note.Style is { Staccato: true } ? 0.5 : 1.0)));
        voice.End = Math.Min(voice.End, start + Math.Max(hold, DampSamples));
        voice.Fade = note.Style is { Staccato: true } or { PalmMute: true } or { Dead: true } ? DampSamples * 2 : ReleaseSamples;
    }

    // ---- Slides ----

    /// <summary>The longest one sound is carried on by slides, in seconds.</summary>
    private const double LongestSlide = 12;

    /// <summary>
    /// A legato slide: the string goes on sounding and its pitch flows to this note, nothing is plucked.
    /// False when there is nothing to slide from (the start of a loop, a muted note): then it is a soft note of its own.
    /// </summary>
    private bool SlideOn(int start, PlayedNote note)
    {
        if (note.Style is not { Legato: true, SlideFrom: not 0, Dead: false, PalmMute: false, IsHarmonic: false } style) return false;
        if (Ringing(start, note.StringIndex) is not { Sound: { } sound } voice) return false;
        var at = (start - voice.Start) / (double)SampleRate;
        var seconds = note.HoldMs / 1000.0;
        if (at < 0.02 || at + seconds > LongestSlide) return false;

        sound.Slide().SlideTo(Semitones(sound.Frequency, note.Frequency), at, seconds, note.Technique);
        sound.IsOver = style.Staccato;
        voice.End = int.MaxValue;
        var rings = style.LetRing && !LeavesToNowhere(note);
        sound.StopsAt = rings ? null : at + seconds * (style.Staccato ? 0.5 : 1);
        if (!rings) Damp(voice, start, note);
        if (LeavesToNowhere(note)) SlideAway(sound, style);
        return true;
    }

    private static void SlideAway(StringSound sound, NoteStyle style)
    {
        sound.Slide().LeaveToNowhere(style.SlideOut);
        sound.IsOver = true;
    }

    private static bool LeavesToNowhere(PlayedNote note) => note is { IsOpen: false, Style: { SlideOut: not 0, Staccato: false } };

    /// <summary>The note still sounding on a string right before a moment, if a finger can slide on from it.</summary>
    private Voice? Ringing(int start, int stringIndex) =>
        stringIndex >= 0 && _ringing.TryGetValue(stringIndex, out var voice) && voice is { Sound.IsOver: false } && voice.Start < start &&
        voice.End >= start - ToSamples(StrumMs) ? voice : null;

    private static double Semitones(double from, double to) => 12 * Math.Log2(to / from);

    public void Rest(int durationMs) => _cursor += ToSamples(durationMs);

    private static PluckOptions? Options(NoteStyle? style)
    {
        if (style is null) return null;
        var volume = style.Accent > 0 ? 1.35 : style.Accent < 0 ? 0.55 : 1.0;
        if (style.IsHarmonic)
        {
            var o = new PluckOptions(volume, Harmonic: Harmonics.Overtone(style));
            return style.Harmonic switch
            {
                HarmonicKind.Natural => o with { Under = 0.15 },                                            // nothing but the bell
                HarmonicKind.Artificial => o with { Under = 0.3, Brightness = 0.7, Volume = volume * 0.9 }, // plucked with another finger
                HarmonicKind.Tap => o with { Under = 0.7, Brightness = 0.45, Volume = volume * 0.85 },      // no pick at all
                HarmonicKind.Semi => o with { LetsThrough = true },
                HarmonicKind.Feedback => o with { Under = 0.5, Brightness = 0.3 },
                HarmonicKind.Pinch => o with { Under = 0.5 }, // the squeal alone, the note choked
                _ => o,
            };
        }
        if (style.PalmMute) return new PluckOptions(volume * 0.9, Brightness: 0.3, MaxFeedback: 0.975, Muted: true); // "chug"
        if (style is { Legato: true, SlideFrom: not 0 }) return new PluckOptions(volume * 0.45, Brightness: 0.3);              // softer still
        if (style.Legato) return new PluckOptions(volume * 0.6, Brightness: 0.45);                                // no pick attack
        return new PluckOptions(volume);
    }

    private Voice Add(Func<float[]> samples, int start, int stringIndex, StringSound? sound = null)
    {
        var voice = new Voice(start, samples, stringIndex) { Sound = sound };
        if (stringIndex >= 0)
        {
            // one note per string: a new note silences the previous one on that string
            if (_ringing.TryGetValue(stringIndex, out var previous) && (long)previous.End + previous.Fade > start)
            {
                previous.End = Math.Min(previous.End, start);
                previous.Fade = DampSamples;
            }
            _ringing[stringIndex] = voice;
        }
        _voices.Add(voice);
        return voice;
    }

    /// <summary>All voices mixed (each faded out where it is damped).</summary>
    private float[] Mix()
    {
        var length = _cursor;
        foreach (var v in _voices)
            length = Math.Max(length, Math.Min(v.Start + v.Samples.Length, v.End == int.MaxValue ? int.MaxValue : v.End + v.Fade));
        var mix = new float[length];
        foreach (var v in _voices)
        {
            var count = v.Samples.Length;
            for (var i = 0; i < count; i++)
            {
                var at = v.Start + i;
                float gain = 1;
                if (at >= v.End)
                {
                    var into = at - v.End;
                    if (into >= v.Fade) break;
                    gain = Fading(into, v.Fade);
                }
                mix[at] += v.Samples[i] * gain;
            }
        }
        return mix;
    }

    /// <summary>
    /// 16-bit samples. With <paramref name="loop"/> the result is exactly as long as the timeline and the
    /// ringing tail after the end is folded back onto the start, so the loop plays seamlessly.
    /// </summary>
    public short[] ToSamples(bool loop = false)
    {
        var full = Mix();
        Instrument.Process(full); // the "amp": drive, cabinet… on all notes together
        foreach (var (overlay, start) in _overlays)
            for (var i = 0; i < overlay.Length && start + i < full.Length; i++)
                if (start + i >= 0) full[start + i] += overlay[i];

        float[] mix;
        if (loop && _cursor > 0)
        {
            mix = new float[_cursor];
            for (var i = 0; i < full.Length; i++) mix[i % _cursor] += full[i];
        }
        else
        {
            mix = full;
        }

        var peak = mix.Length == 0 ? 0f : mix.Max(Math.Abs);
        var gain = peak > 0.9f ? 0.9f / peak : 1f; // normalise only if it would clip
        var samples = new short[mix.Length];
        for (var i = 0; i < mix.Length; i++)
            samples[i] = (short)Math.Clamp(mix[i] * gain * short.MaxValue, short.MinValue, short.MaxValue);
        return samples;
    }

    public byte[] ToWav() => Wav.Encode(ToSamples());

    /// <summary>A sound mixed in after the instrument's effects (metronome clicks), at a sample position.</summary>
    public void AddOverlay(float[] samples, int startSample) => _overlays.Add((samples, startSample));

    private static int ToSamples(int ms) => (int)(ms * (long)SampleRate / 1000);
}
