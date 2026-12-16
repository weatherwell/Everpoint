using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>A whole song plays on a phone: its timeline is quick to ask, its sound is made and forgotten as it goes.</summary>
public class LongSongTests
{
    private static Phrase Song(int bars) => new(
        [.. Enumerable.Range(0, bars * 8).Select(i => new PhraseStep(new NoteDuration(1, 8), [new VoicingNote(i % 6, 5, 50 + i % 12)]))],
        120, 4, [.. Enumerable.Range(0, bars).Select(i => new PhraseBar(4, 4, TempoScale: i % 2 == 0 ? 1 : 1.5))]);

    [Fact]
    public void Timeline_follows_the_tempo_of_every_bar()
    {
        var song = Song(4); // 2 s, 1.333 s, 2 s, 1.333 s
        Assert.Equal(0, song.SecondsAt(0));
        Assert.Equal(1, song.SecondsAt(0.5), 9);
        Assert.Equal(2, song.SecondsAt(1), 9);
        Assert.Equal(2 + 2 / 1.5, song.SecondsAt(2), 9);
        Assert.Equal(2 * (2 + 2 / 1.5) + 2 / 1.5, song.SecondsAt(5), 9); // past the end: at the last bar's tempo
        Assert.Equal(120, song.TempoAt(0.99));
        Assert.Equal(180, song.TempoAt(1));
        Assert.Equal(180, song.TempoAt(50));
        for (var whole = 0.0; whole < 5; whole += 0.13) Assert.Equal(whole, song.WholeAt(song.SecondsAt(whole)), 9);
    }

    [Fact]
    public void Step_at_a_position()
    {
        var song = Song(2);
        Assert.Equal(-1, song.StepAt(-0.1));
        Assert.Equal(0, song.StepAt(0));
        Assert.Equal(0, song.StepAt(0.12));
        Assert.Equal(1, song.StepAt(0.125));
        Assert.Equal(15, song.StepAt(99));
        Assert.Equal(-1, Phrase.Empty.StepAt(0));
    }

    [Fact]
    public void Notes_that_have_sounded_are_forgotten_and_made_again_the_same()
    {
        var renderer = new WaveRenderer(1);
        Song(20).Play(renderer);
        var piece = new float[WaveRenderer.SampleRate];
        var first = new float[WaveRenderer.SampleRate];
        new WaveStream(renderer, loop: false).Read(first);

        var stream = new WaveStream(renderer, loop: false);
        for (var i = 0; i < 10; i++) stream.Read(piece);
        Assert.InRange(renderer.Voices.Count(v => v.IsMade), 0, 6); // only what still rings

        new WaveStream(renderer, loop: false).Read(piece);
        Assert.Equal(first, piece);
    }

    [Fact]
    public void A_short_loop_keeps_its_notes()
    {
        var renderer = new WaveRenderer(1);
        Song(2).Play(renderer);
        var stream = new WaveStream(renderer, loop: true);
        var piece = new float[WaveRenderer.SampleRate];
        for (var i = 0; i < 8; i++) stream.Read(piece);
        Assert.All(renderer.Voices, v => Assert.True(v.IsMade));
    }

    [Theory]
    [InlineData(typeof(SteelAcoustic))]
    [InlineData(typeof(OverdriveElectric))]
    [InlineData(typeof(SynthLead))]
    public void A_short_note_is_made_only_as_far_as_it_is_heard(Type tone)
    {
        var instrument = (Instrument)Activator.CreateInstance(tone)!;
        var whole = instrument.Pluck(220, new Random(1), null, 0.1);
        var damped = instrument.Pluck(220, new Random(1), null, 0.1, new PluckOptions(StopsAt: 0.1));
        Assert.InRange(damped.Length, WaveRenderer.SampleRate * 0.112, WaveRenderer.SampleRate * 0.22);
        Assert.Equal(whole.Take(damped.Length), damped);
    }
}
