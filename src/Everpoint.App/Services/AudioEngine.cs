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
}
