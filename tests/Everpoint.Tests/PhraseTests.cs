using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

public class PhraseTests
{
    private readonly Fretboard _board = new(fretCount: 24);

    private PhraseStep Step(NoteDuration d, params (int s, int f)[] notes) =>
        notes.Aggregate(PhraseStep.Rest(d), (step, n) => step.Toggle(_board, n.s, n.f));

    [Fact]
    public void Durations_are_exact_fractions()
    {
        Assert.Equal(new NoteDuration(3, 8), NoteDuration.Quarter.Dotted());
        Assert.Equal(NoteDuration.Half, NoteDuration.Quarter + NoteDuration.Quarter);
        Assert.Equal(NoteDuration.Whole, NoteDuration.Half.Dotted() + NoteDuration.Quarter);
        Assert.Equal("♩.", NoteDuration.Quarter.Dotted().Symbol);
        Assert.Equal("dotted quarter", NoteDuration.Quarter.Dotted().Name);
        Assert.Equal(NoteDuration.Quarter, NoteDuration.Quarter.Dotted().Undotted);
    }

    [Theory]
    [InlineData(1, 4, 60, 1000)]   // a quarter at 60 BPM = one second
    [InlineData(1, 8, 120, 250)]
    [InlineData(1, 1, 100, 2400)]
    [InlineData(3, 8, 60, 1500)]
    public void Duration_in_milliseconds(int n, int d, int bpm, int ms) =>
        Assert.Equal(ms, new NoteDuration(n, d).ToMilliseconds(bpm));

    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 0)]
    public void Zero_durations_are_rejected(int n, int d) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new NoteDuration(n, d));

    [Fact]
    public void Plays_notes_chords_and_rests_in_time()
    {
        var phrase = new Phrase(
        [
            Step(NoteDuration.Quarter, (1, 0), (2, 2), (3, 2)),   // A5 power chord-ish
            Step(NoteDuration.Eighth, (0, 5)),
            Step(NoteDuration.Eighth),                            // rest
            Step(NoteDuration.Half, (0, 3)),
        ], tempo: 120);

        var player = new RecordingAudioPlayer();
        phrase.Play(player);

        Assert.Single(player.Together);
        Assert.Equal(2, player.Tones.Count);
        Assert.Equal([250], player.Rests);
        Assert.Equal(1, phrase.BarCount);
        Assert.Equal([0, 0.25, 0.375, 0.5], phrase.StepStarts());
    }

    [Fact]
    public void Rendered_length_follows_the_tempo()
    {
        var phrase = new Phrase([Step(NoteDuration.Half, (0, 0)), Step(NoteDuration.Half)], tempo: 60);
        var renderer = new WaveRenderer();
        phrase.Play(renderer);
        Assert.Equal(4000, renderer.DurationMs); // a whole bar at 60 BPM
    }

    [Fact]
    public void Bars_round_up()
    {
        var phrase = new Phrase([Step(NoteDuration.Whole, (0, 0)), Step(NoteDuration.Quarter, (0, 2))]);
        Assert.Equal(2, phrase.BarCount);
        Assert.Equal("Phrase · 2 bars", phrase.Name);
    }

    [Fact]
    public void Editing_returns_new_phrases()
    {
        var p = Phrase.Empty.Insert(0, Step(NoteDuration.Quarter, (0, 3)));
        p = p.Insert(1, Step(NoteDuration.Quarter, (0, 5)));
        p = p.Replace(0, p.Steps[0].Toggle(_board, 1, 2));
        Assert.Equal(2, p.Steps[0].Notes.Count);
        Assert.Single(p.RemoveAt(1).Steps);
        Assert.True(Phrase.Empty.IsEmpty);
    }

    [Fact]
    public void Transpose_moves_every_step()
    {
        var p = new Phrase([Step(NoteDuration.Quarter, (0, 5)), Step(NoteDuration.Quarter, (0, 8))]); // A, C
        var up = (Phrase)p.Transpose(2);
        Assert.Equal([7, 10], up.Steps.Select(s => s.Notes[0].Fret));
    }

    [Fact]
    public void Phrase_survives_the_library()
    {
        var dir = Path.Combine(Path.GetTempPath(), "everpoint-phrase-" + Guid.NewGuid());
        try
        {
            var repo = new JsonElementRepository(Path.Combine(dir, "library.json"));
            var phrase = new Phrase([Step(NoteDuration.Quarter.Dotted(), (0, 5)), Step(NoteDuration.Eighth), Step(NoteDuration.Half, (1, 7), (2, 7))], 90);
            repo.Save(new SavedConstruction("Riff", phrase));

            var loaded = Assert.IsType<Phrase>(Assert.Single(repo.LoadAll()).Element);
            Assert.Equal(90, loaded.Tempo);
            Assert.Equal(new NoteDuration(3, 8), loaded.Steps[0].Duration);
            Assert.True(loaded.Steps[1].IsRest);
            Assert.Equal(2, loaded.Steps[2].Notes.Count);
            Assert.Contains("\"$type\": \"phrase\"", File.ReadAllText(repo.FilePath));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Three_triplet_eighths_make_one_beat()
    {
        var t = NoteDuration.Eighth.Triplet();
        Assert.Equal("1/12", t.ToString());
        Assert.True(t.IsTriplet);
        Assert.False(t.IsDotted);
        Assert.Equal(NoteDuration.Eighth, t.Base);
        Assert.Equal("♪³", t.Symbol);
        Assert.Equal("triplet eighth", t.Name);
        Assert.Equal(NoteDuration.Quarter, t + t + t);
        Assert.Equal(200, t.ToMilliseconds(100));      // 600 ms beat / 3
    }

    [Fact]
    public void Tied_step_keeps_ringing_instead_of_striking_again()
    {
        var phrase = new Phrase([Step(NoteDuration.Quarter, (0, 5)), PhraseStep.Rest(NoteDuration.Quarter)], tempo: 60)
            .SetTied(1, true);
        Assert.True(phrase.Steps[1].Tied);
        Assert.Equal(phrase.Steps[0].Notes, phrase.Steps[1].Notes);

        var player = new RecordingAudioPlayer();
        phrase.Play(player);
        Assert.Single(player.Tones);                    // struck once
        Assert.Equal([1000], player.Rests);             // then held

        Assert.False(phrase.SetTied(1, false).Steps[1].Tied);
        Assert.Same(phrase, phrase.SetTied(0, true));   // the first step has nothing to tie to
    }

    [Fact]
    public void Three_four_bars_are_three_beats_long()
    {
        var waltz = new Phrase(Enumerable.Range(0, 6).Select(_ => Step(NoteDuration.Quarter, (0, 0))).ToList(), beatsPerBar: 3);
        Assert.Equal(2, waltz.BarCount);
        Assert.Equal(0.75, waltz.BarLength);
        Assert.Equal(4, waltz.WithMeter(4).BarCount + 2); // 6 beats in 4/4 = 2 bars (rounded up)
        Assert.Contains("of 3/4", waltz.Describe());
    }

    [Fact]
    public void Old_files_without_ties_or_meter_still_load()
    {
        var json = """{"$type":"phrase","steps":[{"duration":{"numerator":1,"denominator":4},"notes":[]}],"tempo":90}""";
        var phrase = (Phrase)System.Text.Json.JsonSerializer.Deserialize<MusicElement>(json, JsonElementRepository.Options)!;
        Assert.Equal(4, phrase.BeatsPerBar);
        Assert.False(phrase.Steps[0].Tied);
    }
}
