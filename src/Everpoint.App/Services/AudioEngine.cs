using Everpoint.Core.Services;
using Silk.NET.OpenAL;

namespace Everpoint.App.Services;

/// <summary>
/// In-app audio through OpenAL Soft. The sound device is opened once and stays open, so a sound
/// starts within a few milliseconds (instead of starting an external player each time).
/// Every sound is a ready-made buffer of samples played by a "source":
/// a few sources for short sounds (several can ring at once), plus <see cref="Channel"/>s for
/// long, controllable sounds — a phrase (pause / resume / loop) and the metronome (loops forever).
/// </summary>
public sealed unsafe class AudioEngine : IDisposable
{
    private const int Voices = 12;

    private readonly AL _al;
    private readonly ALContext _alc;
    private readonly Device* _device;
    private readonly Context* _context;
    private readonly uint[] _voiceSources = new uint[Voices];
    private readonly uint[] _voiceBuffers = new uint[Voices];
    private int _nextVoice;

    private AudioEngine(AL al, ALContext alc, Device* device, Context* context)
    {
        _al = al;
        _alc = alc;
        _device = device;
        _context = context;
        for (var i = 0; i < Voices; i++) _voiceSources[i] = _al.GenSource();
    }

    /// <summary>Opens the default output device; null if there is none or OpenAL can't load.</summary>
    public static AudioEngine? TryCreate()
    {
        if (IsMuted) return null;
        try
        {
            var alc = ALContext.GetApi(soft: true);
            var al = AL.GetApi(soft: true);
            var device = alc.OpenDevice("");
            if (device == null) return null;
            var context = alc.CreateContext(device, null);
            alc.MakeContextCurrent(context);
            Logger.Info("Audio engine: OpenAL Soft ready");
            return new AudioEngine(al, alc, device, context);
        }
        catch (Exception ex)
        {
            Logger.Error("Audio engine unavailable, falling back to the system player", ex);
            return null;
        }
    }

    /// <summary>Set EVERPOINT_MUTE=1 to run without any sound (screenshots, automated checks).</summary>
    public static bool IsMuted => Environment.GetEnvironmentVariable("EVERPOINT_MUTE") == "1";

    /// <summary>Plays a short sound right away; up to 12 can overlap (the oldest is cut).</summary>
    public void PlayOneShot(short[] samples)
    {
        var i = _nextVoice;
        _nextVoice = (_nextVoice + 1) % Voices;
        var source = _voiceSources[i];
        _al.SourceStop(source);
        _al.SetSourceProperty(source, SourceInteger.Buffer, 0);
        if (_voiceBuffers[i] != 0) _al.DeleteBuffer(_voiceBuffers[i]);
        _voiceBuffers[i] = CreateBuffer(samples);
        _al.SetSourceProperty(source, SourceInteger.Buffer, (int)_voiceBuffers[i]);
        _al.SourcePlay(source);
    }

    public void StopOneShots()
    {
        foreach (var s in _voiceSources) _al.SourceStop(s);
    }

    public Channel CreateChannel() => new(this);

    public StreamChannel CreateStreamChannel() => new(this);

    internal uint CreateBuffer(short[] samples)
    {
        var buffer = _al.GenBuffer();
        fixed (short* p = samples)
            _al.BufferData(buffer, BufferFormat.Mono16, p, samples.Length * sizeof(short), WaveRenderer.SampleRate);
        return buffer;
    }

    internal AL Al => _al;

    public void Dispose()
    {
        foreach (var s in _voiceSources) { _al.SourceStop(s); _al.DeleteSource(s); }
        foreach (var b in _voiceBuffers) if (b != 0) _al.DeleteBuffer(b);
        _alc.MakeContextCurrent(null);
        _alc.DestroyContext(_context);
        _alc.CloseDevice(_device);
    }

    /// <summary>A long sound you can pause, resume, loop and ask "where are you?".</summary>
    public sealed class Channel : IDisposable
    {
        private readonly AudioEngine _engine;
        private readonly uint _source;
        private uint _buffer;
        private int _length;

        internal Channel(AudioEngine engine)
        {
            _engine = engine;
            _source = engine.Al.GenSource();
        }

        /// <summary>Replaces the sound and starts it (optionally from a given sample, looping or not).</summary>
        public void Play(short[] samples, bool loop, int startSample = 0)
        {
            var al = _engine.Al;
            al.SourceStop(_source);
            al.SetSourceProperty(_source, SourceInteger.Buffer, 0);
            if (_buffer != 0) al.DeleteBuffer(_buffer);
            _buffer = _engine.CreateBuffer(samples);
            _length = samples.Length;
            al.SetSourceProperty(_source, SourceInteger.Buffer, (int)_buffer);
            al.SetSourceProperty(_source, SourceBoolean.Looping, loop);
            if (startSample > 0 && startSample < samples.Length)
                al.SetSourceProperty(_source, SourceInteger.SampleOffset, startSample);
            al.SourcePlay(_source);
        }

        public void Pause() => _engine.Al.SourcePause(_source);

        public void Seek(int sample)
        {
            if (_length > 0) _engine.Al.SetSourceProperty(_source, SourceInteger.SampleOffset, Math.Clamp(sample, 0, _length - 1));
        }
        public void Resume() => _engine.Al.SourcePlay(_source);
        public void Stop() => _engine.Al.SourceStop(_source);

        public void SetLooping(bool loop) => _engine.Al.SetSourceProperty(_source, SourceBoolean.Looping, loop);

        public bool IsPlaying => State == SourceState.Playing;
        public bool IsPaused => State == SourceState.Paused;

        /// <summary>Current position in samples, straight from the sound card's clock.</summary>
        public int Position
        {
            get
            {
                _engine.Al.GetSourceProperty(_source, GetSourceInteger.SampleOffset, out int offset);
                return offset;
            }
        }

        public int Length => _length;

        private SourceState State
        {
            get
            {
                _engine.Al.GetSourceProperty(_source, GetSourceInteger.SourceState, out int state);
                return (SourceState)state;
            }
        }

        public void Dispose()
        {
            var al = _engine.Al;
            al.SourceStop(_source);
            al.DeleteSource(_source);
            if (_buffer != 0) al.DeleteBuffer(_buffer);
        }
    }

    /// <summary>
    /// A sound made while it plays: a <see cref="WaveStream"/> is read in pieces of 1024 samples (23 ms) and only
    /// three pieces wait in the sound card's queue. So a change (another tempo, another tone) is heard after
    /// about 70 ms, without waiting for a whole song to be rendered. A background thread keeps the queue
    /// full and synthesises upcoming notes ahead of time.
    /// </summary>
    public sealed class StreamChannel : IDisposable
    {
        public const int PieceSamples = 1024;
        private const int Depth = 3;
        private const int PrefetchAhead = WaveRenderer.SampleRate * 3 / 2;

        private readonly record struct Piece(uint Buffer, long Start, int Count, object? Tag);

        private readonly AudioEngine _engine;
        private readonly uint _source;
        private readonly object _sync = new();
        private readonly Queue<Piece> _queue = new();
        private readonly Stack<uint> _free = new();
        private readonly float[] _mix = new float[PieceSamples];
        private readonly float[] _old = new float[PieceSamples];
        private readonly short[] _pcm = new short[PieceSamples];
        private readonly Thread _thread;
        private readonly AutoResetEvent _wake = new(false);
        private WaveStream? _stream;
        private object? _tag;
        private WaveStream? _fadeFrom; // the sound being replaced: faded out over the next piece
        private bool _active, _paused, _disposed;
        private (object? Tag, long Sample) _last;

        internal StreamChannel(AudioEngine engine)
        {
            _engine = engine;
            _source = engine.Al.GenSource();
            _thread = new Thread(Feed) { IsBackground = true, Name = "Everpoint audio stream", Priority = ThreadPriority.Highest };
            _thread.Start();
        }

        /// <summary>Plays a stream from its position (or holds it paused there). <paramref name="tag"/> comes back with the position.</summary>
        public void Start(WaveStream stream, object? tag, bool paused)
        {
            lock (_sync)
            {
                Flush();
                _stream = stream;
                _tag = tag;
                _fadeFrom = null;
                _paused = paused;
                _active = true;
                _last = (tag, stream.Position);
                while (_queue.Count < Depth && QueuePiece()) { }
                if (!paused && _queue.Count > 0) _engine.Al.SourcePlay(_source);
            }
            _wake.Set();
        }

        /// <summary>
        /// Carries on with another stream right after what is already queued (~70 ms), crossfading into it.
        /// <paramref name="next"/> gets the stream being replaced (its position is where the new one should start)
        /// and its tag; null = keep the old one. False if nothing is playing.
        /// </summary>
        public bool Replace(Func<WaveStream, object?, (WaveStream Stream, object? Tag)?> next)
        {
            lock (_sync)
            {
                if (!_active || _stream is null) return false;
                if (next(_stream, _tag) is not { } replacement) return false;
                _fadeFrom = _stream;
                (_stream, _tag) = replacement;
                return true;
            }
        }

        public void Pause()
        {
            lock (_sync) { _paused = true; _engine.Al.SourcePause(_source); }
        }

        public void Resume()
        {
            lock (_sync)
            {
                _paused = false;
                if (_queue.Count > 0) _engine.Al.SourcePlay(_source);
            }
            _wake.Set();
        }

        public void Stop()
        {
            lock (_sync)
            {
                Flush();
                _stream = _fadeFrom = null;
                _active = false;
            }
        }

        public void SetLooping(bool loop)
        {
            lock (_sync) { if (_stream is not null) _stream.Loop = loop; }
        }

        public bool IsPlaying { get { lock (_sync) return _active && !_paused; } }
        public bool IsPaused { get { lock (_sync) return _active && _paused; } }

        /// <summary>The sample being heard now (straight from the sound card's clock) and the tag of its stream.</summary>
        public (object? Tag, long Sample) Position
        {
            get
            {
                lock (_sync)
                {
                    Reclaim();
                    _engine.Al.GetSourceProperty(_source, GetSourceInteger.SampleOffset, out int offset);
                    foreach (var piece in _queue)
                    {
                        if (offset < piece.Count) return (piece.Tag, piece.Start + offset);
                        offset -= piece.Count;
                    }
                    return _last;
                }
            }
        }

        private void Feed()
        {
            while (!_disposed)
            {
                _wake.WaitOne(5);
                lock (_sync)
                {
                    if (_disposed || !_active || _stream is null) continue;
                    Reclaim();
                    while (_queue.Count < Depth && QueuePiece()) { }
                    if (!_paused && State != SourceState.Playing)
                    {
                        if (_queue.Count > 0) _engine.Al.SourcePlay(_source);    // ran dry for a moment: go on
                        else if (_stream.IsFinished) _active = false;           // played to the end
                    }
                    _stream.Prefetch(PrefetchAhead, 2); // a couple of upcoming notes at a time: the lock stays short
                }
            }
        }

        /// <summary>Mixes the next piece and queues it; false when the stream has nothing more.</summary>
        private bool QueuePiece()
        {
            if (_stream is null) return false;
            var start = _stream.Position;
            if (_stream.Read(_mix) == 0) return false;
            if (_fadeFrom is not null)
            {
                Array.Clear(_old);
                _fadeFrom.Read(_old);
                for (var i = 0; i < PieceSamples; i++)
                {
                    var w = i / (float)PieceSamples;
                    _mix[i] = _mix[i] * w + _old[i] * (1 - w);
                }
                _fadeFrom = null;
            }
            for (var i = 0; i < PieceSamples; i++) _pcm[i] = (short)Math.Clamp(_mix[i] * short.MaxValue, short.MinValue, short.MaxValue);

            var al = _engine.Al;
            var buffer = _free.Count > 0 ? _free.Pop() : al.GenBuffer();
            fixed (short* p = _pcm)
                al.BufferData(buffer, BufferFormat.Mono16, p, PieceSamples * sizeof(short), WaveRenderer.SampleRate);
            al.SourceQueueBuffers(_source, 1, &buffer);
            _queue.Enqueue(new Piece(buffer, start, PieceSamples, _tag));
            return true;
        }

        /// <summary>Takes back the pieces that have been heard.</summary>
        private void Reclaim()
        {
            var al = _engine.Al;
            al.GetSourceProperty(_source, GetSourceInteger.BuffersProcessed, out int done);
            for (var i = 0; i < done && _queue.Count > 0; i++)
            {
                uint buffer;
                al.SourceUnqueueBuffers(_source, 1, &buffer);
                var piece = _queue.Dequeue();
                _last = (piece.Tag, piece.Start + piece.Count);
                _free.Push(buffer);
            }
        }

        private void Flush()
        {
            var al = _engine.Al;
            // rewound, not just stopped: pieces queued on a stopped source count as already heard, so a start or jump
            // held paused would quietly run through the song while it waits
            al.SourceRewind(_source);
            al.SetSourceProperty(_source, SourceInteger.Buffer, 0); // drops everything queued
            while (_queue.Count > 0) _free.Push(_queue.Dequeue().Buffer);
        }

        private SourceState State
        {
            get
            {
                _engine.Al.GetSourceProperty(_source, GetSourceInteger.SourceState, out int state);
                return (SourceState)state;
            }
        }

        public void Dispose()
        {
            lock (_sync) { _disposed = true; Flush(); }
            _wake.Set();
            _thread.Join(500);
            var al = _engine.Al;
            al.DeleteSource(_source);
            while (_free.Count > 0) al.DeleteBuffer(_free.Pop());
            _wake.Dispose();
        }
    }
}
