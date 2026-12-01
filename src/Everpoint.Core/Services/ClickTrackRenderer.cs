namespace Everpoint.Core.Services;

/// <summary>Renders a metronome click track to a WAV file (16-bit mono), so timing is sample-exact.</summary>
public static class ClickTrackRenderer
{
    public const int MinBpm = 40;
    public const int MaxBpm = 220;

    /// <param name="bpm">Beats per minute, 40–220.</param>
    /// <param name="seconds">Length of the track.</param>
    /// <param name="beatsPerBar">The first beat of each bar gets a higher, accented click; 0 = all clicks the same.</param>
    public static byte[] Render(int bpm, double seconds = 60, int beatsPerBar = 4)
    {
        if (bpm is < MinBpm or > MaxBpm)
            throw new ArgumentOutOfRangeException(nameof(bpm), bpm, $"Tempo must be {MinBpm}–{MaxBpm} BPM");

        const int rate = WaveRenderer.SampleRate;
        var total = (int)(seconds * rate);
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

        using var ms = new MemoryStream(44 + total * 2);
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + total * 2); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(total * 2);
        foreach (var s in samples) w.Write(s);
        w.Flush();
        return ms.ToArray();
    }
}
