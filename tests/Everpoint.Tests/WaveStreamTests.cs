using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>Playing piece by piece must sound exactly like rendering the whole thing first.</summary>
public class WaveStreamTests
{
    private static WaveRenderer Scale(Instrument? instrument = null)
    {
        var r = new WaveRenderer(seed: 3, instrument);
        new Scale(9, ScaleType.MinorPentatonic).Play(r);
        return r;
    }

    private static float[] ReadAll(WaveStream stream, int pieces, int pieceSize = 1024)
    {
        var all = new List<float>();
        var piece = new float[pieceSize];
        for (var i = 0; i < pieces && stream.Read(piece) > 0; i++) all.AddRange(piece);
        return [.. all];
    }

    private static float[] Whole(WaveRenderer r, bool loop = false) =>
        [.. r.ToSamples(loop).Select(s => s / (float)short.MaxValue)];

    [Theory]
    [InlineData(typeof(SteelAcoustic))]
    [InlineData(typeof(OverdriveElectric))] // the amp's filters carry over from piece to piece
    public void Streamed_sound_equals_the_whole_render(Type tone)
    {
        var r = Scale((Instrument)Activator.CreateInstance(tone)!);
        var whole = Whole(r);
        var streamed = ReadAll(new WaveStream(r, loop: false), 10_000);
        Assert.True(streamed.Length >= whole.Length);
        for (var i = 0; i < whole.Length; i++) Assert.InRange(streamed[i] - whole[i], -1e-3f, 1e-3f);
        Assert.All(streamed.Skip(whole.Length), s => Assert.InRange(s, -1e-3f, 1e-3f)); // silence after the end
    }

    [Fact]
    public void Stream_finishes_when_the_last_note_has_died_away()
    {
        var stream = new WaveStream(Scale(), loop: false);
        ReadAll(stream, 10_000);
        Assert.True(stream.IsFinished);
        Assert.Equal(0, stream.Read(new float[16]));
    }

    [Fact]
    public void Looped_stream_repeats_with_the_tail_ringing_into_the_start()
    {
        var r = Scale();
        var folded = Whole(r, loop: true);
        var stream = new WaveStream(r, loop: true);
        var two = ReadAll(stream, (2 * stream.Length) / 1024 + 1);
        // the second time round has the first one's tail in it: the same as the folded loop render
        for (var i = 0; i < folded.Length; i++) Assert.InRange(two[stream.Length + i] - folded[i], -1e-3f, 1e-3f);
        Assert.False(stream.IsFinished);
    }

    [Fact]
    public void Starting_in_the_middle_sounds_like_having_played_up_to_there()
    {
        var r = Scale();
        var whole = Whole(r);
        var from = r.TimelineSamples / 2 + 123; // in the middle of a ringing note
        var streamed = ReadAll(new WaveStream(r, loop: false, from), 50);
        for (var i = 0; i < 20_000; i++) Assert.InRange(streamed[i] - whole[from + i], -1e-3f, 1e-3f);
    }

    [Fact]
    public void Notes_are_synthesised_only_when_needed()
    {
        var r = new WaveRenderer(seed: 3);
        for (var i = 0; i < 20; i++) new Scale(9, ScaleType.MinorPentatonic).Play(r); // about a minute
        var stream = new WaveStream(r, loop: false, r.TimelineSamples - 10);
        ReadAll(stream, 1);
        Assert.False(r.Voices[0].IsMade);  // the first note died away long before: never synthesised
        Assert.True(r.Voices[^1].IsMade);
    }

    [Fact]
    public void Limiter_leaves_quiet_sound_alone_and_never_clips()
    {
        Assert.Equal(0.5f, WaveStream.Limit(0.5f));
        Assert.Equal(-0.3f, WaveStream.Limit(-0.3f));
        Assert.InRange(WaveStream.Limit(5f), 0.85f, 0.901f);
        Assert.InRange(WaveStream.Limit(-5f), -0.901f, -0.85f);
    }
}
