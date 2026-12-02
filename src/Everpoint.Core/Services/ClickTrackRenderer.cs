using Everpoint.Core.Model;

namespace Everpoint.Core.Services;

/// <summary>Renders a metronome click track to a WAV file (16-bit mono), so timing is sample-exact.</summary>
public static class ClickTrackRenderer
{
    public const int MinBpm = 40;
    public const int MaxBpm = 220;

    /// <param name="bpm">Beats per minute, 40–220.</param>
    /// <param name="seconds">Length of the track.</param>
    /// <param name="beatsPerBar">The first beat of each bar gets a higher, accented click; 0 = all clicks the same.</param>
    public static byte[] Render(int bpm, double seconds = 60, int beatsPerBar = 4) =>
        Wav.Encode(RenderSamples(bpm, (int)(seconds * WaveRenderer.SampleRate), beatsPerBar));

    /// <summary>
    /// Exactly one bar (one beat when there are no accents) — loop it and the metronome runs forever
    /// with sample-exact timing.
    /// </summary>
    public static short[] RenderLoop(int bpm, int beatsPerBar = 4)
    {
        var beats = Math.Max(1, beatsPerBar);
        var length = (int)Math.Round(beats * 60.0 / bpm * WaveRenderer.SampleRate);
        return RenderSamples(bpm, length, beatsPerBar);
    }

    /// <summary>
    /// A count-in before playing: <paramref name="beats"/> clicks at any tempo (practising at 10 % speed is slow),
    /// the first one accented.
    /// </summary>
    public static short[] RenderCountIn(double bpm, int beats)
    {
        if (bpm <= 0 || beats <= 0) return [];
        var length = (int)Math.Round(beats * 60.0 / bpm * WaveRenderer.SampleRate);
        return Clicks(bpm, length, beats);
    }

    /// <summary>One click: higher and louder on the first beat of a bar.</summary>
    public static float[] Click(bool accent)
    {
        const int rate = WaveRenderer.SampleRate;
        var length = rate * 30 / 1000;
        var freq = accent ? 2000.0 : 1400.0;
        var volume = accent ? 0.8 : 0.55;
        var click = new float[length];
        for (var i = 0; i < length; i++)
            click[i] = (float)(Math.Sin(2 * Math.PI * freq * i / rate) * Math.Exp(-i / (length / 6.0)) * volume);
        return click;
    }

    /// <summary>
    /// The metronome inside a phrase's sound: a click on every beat of every bar (its own time signature, so 6/8 clicks
    /// eighths) at the tempo in force there — it stays with the music through tempo and meter changes.
    /// </summary>
    /// <param name="accents">Accent the first beat of each bar.</param>
    public static void AddPhraseClicks(WaveRenderer renderer, Phrase phrase, bool accents)
    {
        var bars = phrase.Bars is { Count: > 0 } own
            ? own.Select(b => (b.Numerator, b.Denominator)).ToList()
            : Enumerable.Repeat((phrase.BeatsPerBar, 4), Math.Max(1, phrase.BarCount)).ToList();
        var accent = Click(true);
        var plain = Click(false);
        var t = 0.0;
        foreach (var (beats, unit) in bars)
        {
            for (var b = 0; b < beats; b++)
            {
                var whole = t + b / (double)unit;
                if (whole >= phrase.Length - 1e-9) return;
                renderer.AddOverlay(accents && b == 0 ? accent : plain, (int)Math.Round(phrase.SecondsAt(whole) * WaveRenderer.SampleRate));
            }
            t += beats / (double)unit;
        }
    }

    private static short[] RenderSamples(int bpm, int total, int beatsPerBar)
    {
        if (bpm is < MinBpm or > MaxBpm)
            throw new ArgumentOutOfRangeException(nameof(bpm), bpm, $"Tempo must be {MinBpm}–{MaxBpm} BPM");
        return Clicks(bpm, total, beatsPerBar);
    }

    private static short[] Clicks(double bpm, int total, int beatsPerBar)
    {
        const int rate = WaveRenderer.SampleRate;
        var samples = new short[total];
        var beatLength = rate * 60.0 / bpm;
        var clickLength = rate * 30 / 1000; // 30 ms

        for (var beat = 0; ; beat++)
        {
            var start = (int)Math.Round(beat * beatLength);
            if (start >= total) break;
            var accent = beatsPerBar > 0 && beat % beatsPerBar == 0;
            var freq = accent ? 2000.0 : 1400.0;
            var volume = accent ? 0.8 : 0.55;
            for (var i = 0; i < clickLength && start + i < total; i++)
            {
                var t = i / (double)rate;
                var envelope = Math.Exp(-i / (clickLength / 6.0));
                samples[start + i] = (short)(Math.Sin(2 * Math.PI * freq * t) * envelope * volume * short.MaxValue);
            }
        }
        return samples;
    }
}
