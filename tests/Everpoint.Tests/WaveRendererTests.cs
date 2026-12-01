using Everpoint.Core.Model;
using Everpoint.Core.Services;

namespace Everpoint.Tests;

public class WaveRendererTests
{
    private static int DataSize(byte[] wav) => BitConverter.ToInt32(wav, 40);

    [Fact]
    public void Empty_render_is_a_valid_wav_header()
    {
        var wav = new WaveRenderer().ToWav();
        Assert.Equal(44, wav.Length);
        Assert.Equal("RIFF"u8.ToArray(), wav[..4]);
        Assert.Equal("WAVE"u8.ToArray(), wav[8..12]);
        Assert.Equal(WaveRenderer.SampleRate, BitConverter.ToInt32(wav, 24));
        Assert.Equal(0, DataSize(wav));
    }

    [Fact]
    public void Scale_plays_notes_one_after_another()
    {
        var r = new WaveRenderer();
        new Scale(9, ScaleType.MinorPentatonic).Play(r);
        Assert.Equal(6 * Scale.NoteDurationMs, r.DurationMs);
    }

    [Fact]
    public void Chord_takes_the_time_of_one_strum()
    {
        var r = new WaveRenderer();
        new Chord(0, ChordQuality.Major).Play(r);
        Assert.Equal(Chord.DurationMs, r.DurationMs);
    }

    [Fact]
    public void Rendered_note_is_audible_and_does_not_clip()
    {
        var r = new WaveRenderer();
        new Chord(0, ChordQuality.Major, ChordExtension.Seventh, ChordExtension.Ninth).Play(r);
        var wav = r.ToWav();
        Assert.Equal(wav.Length - 44, DataSize(wav));
        var samples = Enumerable.Range(0, (wav.Length - 44) / 2).Select(i => BitConverter.ToInt16(wav, 44 + i * 2)).ToList();
        var peak = samples.Max(s => Math.Abs((int)s));
        Assert.InRange(peak, 3000, short.MaxValue);
    }

    [Fact]
    public void Same_seed_gives_same_sound() =>
        Assert.Equal(Render(), Render());

    private static byte[] Render()
    {
        var r = new WaveRenderer(seed: 7);
        new Note("A").Play(r);
        return r.ToWav();
    }

    [Fact]
    public void Loop_render_is_exactly_the_timeline_long_with_the_tail_folded_back()
    {
        var r = new WaveRenderer();
        new Note("A").Play(r);                        // 600 ms timeline, but the string rings 1.6 s
        var plain = r.ToSamples();
        var loop = r.ToSamples(loop: true);
        Assert.Equal(WaveRenderer.SampleRate * 600 / 1000, loop.Length);
        Assert.True(plain.Length > loop.Length);
        Assert.Contains(loop.Take(1000), s => s != 0);
    }
}
