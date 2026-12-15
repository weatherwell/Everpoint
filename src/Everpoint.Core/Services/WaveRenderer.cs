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
    public void PlayNotes(IReadOnlyList<PlayedNote> notes, int durationMs, Articulation? articulation = null)
    {
        var strum = notes.Count > 1 ? ToSamples(StrumMs) : 0;
        var offset = 0;
        foreach (var note in notes)
        {
            AddNote(_cursor + offset, note, note.IsOpen ? null : articulation);
            offset += strum;
        }
        _cursor += ToSamples(durationMs);
    }

    /// <summary>
    /// A note at a moment of its own (seconds from the start) instead of after the previous one — for parts read
    /// from a score note by note, like the other tracks of a song. The timeline grows to include it.
    /// </summary>
    public void PlayAt(double seconds, PlayedNote note, Articulation? articulation = null)
    {
        var start = (int)Math.Round(seconds * SampleRate);
        AddNote(start, note, articulation);
        _cursor = Math.Max(_cursor, start);
    }

    /// <summary>Makes the timeline at least this long (a part that must loop together with another one).</summary>
    public void ExtendTo(double seconds) => _cursor = Math.Max(_cursor, (int)Math.Round(seconds * SampleRate));

    private void AddNote(int start, PlayedNote note, Articulation? articulation)
    {
        var style = note.Style;
        var seconds = note.HoldMs / 1000.0;

        var seed = _random.Next();
        Func<float[]> samples;
        if (style is { Dead: true })
        {
            var scale = style.Accent < 0 ? 0.5 : 1;
            samples = () => Instrument.Thump(new Random(seed), scale);
        }
        else
        {
            var frequency = note.Frequency * (style is { HarmonicShift: not 0 } ? Math.Pow(2, style.HarmonicShift / 12.0) : 1);
            var technique = WithSlide(articulation, style, seconds);
            var options = Options(style);
            if (style is not { LetRing: true }) // it will be damped at its length: tell the instrument
                options = (options ?? PluckOptions.Normal) with { StopsAt = seconds * (style is { Staccato: true } ? 0.5 : 1.0) };
            var stringIndex = note.StringIndex;
            samples = () => Instrument.Pluck(frequency, new Random(seed), technique, seconds, options, stringIndex);
        }

        var voice = Add(samples, start, note.StringIndex);
        if (style is not { LetRing: true })
        {
            // a note stops after its length (staccato: half of it) unless it is marked "let ring"
            var hold = ToSamples((int)(note.HoldMs * (style is { Staccato: true } ? 0.5 : 1.0)));
            voice.End = Math.Min(voice.End, start + Math.Max(hold, DampSamples));
        }
    }

    public void Rest(int durationMs) => _cursor += ToSamples(durationMs);

    /// <summary>A slide into the note: its pitch starts away from the target and glides in quickly.</summary>
    private static Articulation? WithSlide(Articulation? articulation, NoteStyle? style, double seconds)
    {
        if (style is not { SlideFrom: not 0 } s) return articulation;
        var glide = Math.Min(0.6, 0.09 / Math.Max(seconds, 0.05)); // ~90 ms, as a fraction of the note
        var curve = new List<BendPoint> { new(0, s.SlideFrom), new(glide, 0) };
        return (articulation ?? new Articulation()) with { Curve = articulation?.Curve ?? curve };
    }

    private static PluckOptions? Options(NoteStyle? style)
    {
        if (style is null) return null;
        var volume = style.Accent > 0 ? 1.35 : style.Accent < 0 ? 0.55 : 1.0;
        if (style.HarmonicShift != 0) return new PluckOptions(volume * 0.8, Brightness: 0.25, PluckPosition: 0.5); // bell-like
        if (style.PalmMute) return new PluckOptions(volume * 0.9, Brightness: 0.3, MaxFeedback: 0.975, Muted: true); // "chug"
        if (style.Legato) return new PluckOptions(volume * 0.6, Brightness: 0.45);                                // no pick attack
        return new PluckOptions(volume);
    }

    private Voice Add(Func<float[]> samples, int start, int stringIndex)
    {
        var voice = new Voice(start, samples, stringIndex);
        if (stringIndex >= 0)
        {
            // one note per string: a new note silences the previous one on that string
            if (_ringing.TryGetValue(stringIndex, out var previous)) previous.End = Math.Min(previous.End, start);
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
            length = Math.Max(length, Math.Min(v.Start + v.Samples.Length, v.End == int.MaxValue ? int.MaxValue : v.End + DampSamples));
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
                    if (into >= DampSamples) break;
                    gain = 1 - into / (float)DampSamples;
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
