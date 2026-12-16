using Everpoint.Core.Sound;

namespace Everpoint.Core.Services;

/// <summary>
/// Plays what a <see cref="WaveRenderer"/> recorded piece by piece instead of mixing the whole song first.
/// A piece of a few milliseconds is mixed just before the sound card needs it, and a note is synthesised only
/// when it is about to sound. So playback can start (or carry on at another tempo) at once, anywhere in a song,
/// instead of waiting for the whole song to be rendered.
/// Positions are samples on the renderer's timeline; when looping they keep growing (the second time
/// round starts at <see cref="Length"/>).
/// </summary>
public sealed class WaveStream
{
    /// <summary>The longest a note can ring, for starting in the middle: older notes are certainly silent.</summary>
    private const int MaxRingSamples = WaveRenderer.SampleRate * 15;

    /// <summary>A loop up to this long keeps its notes for the next time round; anything longer frees them as it goes.</summary>
    private const int KeptLoopSamples = WaveRenderer.SampleRate * 20;

    private readonly Lane _notes;
    private readonly Lane _clicks; // metronome: after the amp
    private readonly Instrument _instrument;
    private readonly AmpState _amp = new();
    private readonly List<Part> _parts = []; // other tracks playing along, each through its own amp
    private float[] _scratch = [];

    /// <summary>A backing part: its notes, its instrument's amp, how loud it sits.</summary>
    private sealed record Part(Lane Notes, Instrument Instrument, AmpState Amp, float Gain);

    /// <param name="backing">Other parts that play along (e.g. bass and drums of the song), each with its gain.</param>
    public WaveStream(WaveRenderer renderer, bool loop, int startSample = 0,
        IReadOnlyList<(WaveRenderer Renderer, float Gain)>? backing = null)
    {
        _instrument = renderer.Instrument;
        Length = renderer.TimelineSamples;
        Loop = loop;
        _notes = new Lane(this, renderer.Voices.Select(v => new Item(v.Start, v.End, v, null)));
        _clicks = new Lane(this, renderer.Overlays.Select(o => new Item(o.Start, int.MaxValue, null, o.Samples)));
        // in the middle of a song the amp and the guitar's body are already sounding: play the last moment before, unheard
        var start = Math.Clamp(startSample, 0, Math.Max(Length - 1, 0));
        var before = Math.Min(start, WaveRenderer.SampleRate / 5);
        Position = start - before;
        _notes.Seek(Position);
        _clicks.Seek(Position);
        foreach (var (part, gain) in backing ?? [])
        {
            var lane = new Lane(this, part.Voices.Select(v => new Item(v.Start, v.End, v, null)));
            lane.Seek(Position);
            _parts.Add(new Part(lane, part.Instrument, new AmpState(), gain));
        }
        if (before > 0) Read(new float[before]);
    }

    /// <summary>Length of the timeline in samples (one time round when looping).</summary>
    public int Length { get; }

    /// <summary>Whether it starts again from the beginning at the end (can be switched while playing).</summary>
    public bool Loop { get; set; }

    /// <summary>A whole song's notes would take hundreds of megabytes: a note that has sounded is forgotten.</summary>
    private bool ForgetsPlayed => !(Loop && Length <= KeptLoopSamples);

    /// <summary>The next sample <see cref="Read"/> will give, on the timeline.</summary>
    public long Position { get; private set; }

    /// <summary>Nothing more to play: past the end and every note has died away.</summary>
    public bool IsFinished => !(Loop && Length > 0) && Position >= Length && _notes.IsIdle && _clicks.IsIdle && _parts.All(p => p.Notes.IsIdle);

    /// <summary>
    /// Mixes the next piece into <paramref name="output"/>: notes, amp, metronome, then a soft limiter (instead of
    /// turning the whole song down, which needs the whole song). Returns how many samples it gave (0 when finished).
    /// </summary>
    public int Read(Span<float> output)
    {
        if (IsFinished) return 0;
        output.Clear();
        _notes.Mix(output, Position);
        _instrument.Process(output, _amp);
        if (_parts.Count > 0)
        {
            if (_scratch.Length < output.Length) _scratch = new float[output.Length];
            var piece = _scratch.AsSpan(0, output.Length);
            foreach (var part in _parts)
            {
                piece.Clear();
                part.Notes.Mix(piece, Position);
                part.Instrument.Process(piece, part.Amp);
                for (var i = 0; i < output.Length; i++) output[i] += piece[i] * part.Gain;
            }
        }
        _clicks.Mix(output, Position);
        for (var i = 0; i < output.Length; i++) output[i] = Limit(output[i]);
        Position += output.Length;
        return output.Length;
    }

    /// <summary>Synthesises up to <paramref name="count"/> notes that start within <paramref name="ahead"/> samples, so later reads are quick.</summary>
    public int Prefetch(int ahead, int count)
    {
        var made = _notes.Prefetch(Position + ahead, count);
        foreach (var part in _parts)
            if (made < count) made += part.Notes.Prefetch(Position + ahead, count - made);
        return made;
    }

    /// <summary>Unchanged up to 0.6, then bends smoothly towards 0.9: loud chords are tamed without clipping.</summary>
    public static float Limit(float x)
    {
        var a = MathF.Abs(x);
        if (a <= 0.6f) return x;
        var y = 0.6f + 0.3f * MathF.Tanh((a - 0.6f) / 0.3f);
        return x < 0 ? -y : y;
    }

    /// <param name="End">Where it is damped (faded out over a few ms); int.MaxValue = rings out.</param>
    private readonly record struct Item(int Start, int End, WaveRenderer.Voice? Voice, float[]? Fixed)
    {
        public float[] Samples => Voice?.Samples ?? Fixed!;
        public int Fade => Voice?.Fade ?? WaveRenderer.DampSamples;
        public bool IsMade => Voice?.IsMade ?? true;
    }

    /// <summary>Sounds sorted by start, the ones sounding now, and where the next one is.</summary>
    private sealed class Lane
    {
        private readonly WaveStream _owner;
        private readonly Item[] _items;
        private readonly List<(Item Item, long Offset, float[] Samples)> _active = [];
        private int _next;
        private long _offset; // which time round (multiples of Length) _next belongs to

        public Lane(WaveStream owner, IEnumerable<Item> items)
        {
            _owner = owner;
            _items = [.. items.OrderBy(i => i.Start)];
        }

        private bool Wraps => _owner.Loop && _owner.Length > 0 && _items.Length > 0;

        public bool IsIdle => _next >= _items.Length && _active.Count == 0;

        /// <summary>Starts at <paramref name="t"/>: the notes still ringing there sound from their middle.</summary>
        public void Seek(long t)
        {
            _active.Clear();
            // when looping, the end of the previous time round may still ring at the start
            long[] offsets = Wraps ? [-_owner.Length, 0] : [0];
            foreach (var offset in offsets)
                foreach (var item in _items)
                {
                    var start = item.Start + offset;
                    if (start >= t || start < t - MaxRingSamples) continue;
                    if (item.End != int.MaxValue && item.End + offset + item.Fade <= t) continue;
                    var samples = item.Samples;
                    if (start + samples.Length <= t) { Forget(item); continue; }
                    _active.Add((item, offset, samples));
                }
            _offset = 0;
            _next = Array.FindIndex(_items, i => i.Start >= t);
            if (_next < 0) _next = _items.Length;
        }

        public void Mix(Span<float> output, long from)
        {
            var to = from + output.Length;
            while (true)
            {
                if (_next >= _items.Length)
                {
                    if (!Wraps) break;
                    _next = 0;
                    _offset += _owner.Length;
                }
                var item = _items[_next];
                if (item.Start + _offset >= to) break;
                _active.Add((item, _offset, item.Samples));
                _next++;
            }

            for (var k = _active.Count - 1; k >= 0; k--)
            {
                var (item, offset, samples) = _active[k];
                var start = item.Start + offset;
                var end = item.End == int.MaxValue ? long.MaxValue : item.End + offset;
                var stop = Math.Min(start + samples.Length, end == long.MaxValue ? long.MaxValue : end + item.Fade);
                var a = Math.Max(from, start);
                var b = Math.Min(to, stop);
                for (var x = a; x < b; x++)
                {
                    var gain = x < end ? 1f : WaveRenderer.Fading(x - end, item.Fade);
                    output[(int)(x - from)] += samples[x - start] * gain;
                }
                if (stop <= to)
                {
                    _active.RemoveAt(k);
                    Forget(item);
                }
            }
        }

        private void Forget(Item item)
        {
            if (_owner.ForgetsPlayed) item.Voice?.Release();
        }

        public int Prefetch(long until, int count)
        {
            var made = 0;
            var i = _next;
            var offset = _offset;
            for (var seen = 0; seen < _items.Length && made < count; seen++)
            {
                if (i >= _items.Length)
                {
                    if (!Wraps) break;
                    i = 0;
                    offset += _owner.Length;
                }
                var item = _items[i];
                if (item.Start + offset >= until) break;
                if (!item.IsMade) { _ = item.Samples; made++; }
                i++;
            }
            return made;
        }
    }
}
