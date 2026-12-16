using System.IO.Compression;
using Everpoint.Core.Export;
using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>Slides: a note flowing into the next one, and slides that start or end nowhere.</summary>
public class SlideTests
{
    private static readonly Fretboard Board = new(Tuning.Standard, 24);

    private static PhraseStep Step(NoteDuration d, int s, int fret, NoteStyle? style = null) =>
        new(d, [new VoicingNote(s, fret, Board.GetMidiAt(s, fret), style)], Marks: style is null ? null : string.Join(" ", style.Marks));

    private static float[] Sound(Instrument tone, params PhraseStep[] steps)
    {
        var renderer = new WaveRenderer(1, tone);
        new Phrase(steps, 120).Play(renderer); // a quarter = 0.5 s
        return [.. renderer.ToSamples().Select(s => s / 32768f)];
    }

    private static double Loud(float[] x, double from, double to)
    {
        var part = x[(int)(from * 44100)..(int)(to * 44100)];
        return Math.Sqrt(part.Average(v => v * v));
    }

    /// <summary>The pitch of a piece of sound: where it repeats itself best, between 80 and 700 Hz.</summary>
    private static double Pitch(float[] x, double at)
    {
        var start = (int)(at * 44100);
        var best = Enumerable.Range(50, 500).Select(lag =>
        {
            double ab = 0, aa = 0, bb = 0;
            for (var i = start; i < start + 1400; i++) { ab += x[i] * x[i + lag]; aa += x[i] * x[i]; bb += x[i + lag] * x[i + lag]; }
            return (lag, r: ab / Math.Sqrt(aa * bb + 1e-12));
        }).ToList();
        var top = best.Max(b => b.r);
        return 44100.0 / best.First(b => b.r > top - 0.03).lag;
    }

    public static TheoryData<int> Tones => [.. Enumerable.Range(0, Instrument.All.Count)];

    [Theory, MemberData(nameof(Tones))]
    public void A_legato_slide_flows_into_the_next_note(int tone)
    {
        var slide = new NoteStyle(Legato: true, SlideFrom: -5);
        var x = Sound(Instrument.All[tone], Step(NoteDuration.Quarter, 2, 5), Step(NoteDuration.Quarter, 2, 10, slide));
        double from = Note.FrequencyOfMidi(55), to = Note.FrequencyOfMidi(60);
        Assert.InRange(Pitch(x, 0.2), from * 0.97, from * 1.03);
        Assert.InRange(Pitch(x, 0.415), from * 1.02, to * 0.985); // on the way
        Assert.InRange(Pitch(x, 0.6), to * 0.97, to * 1.03);
    }

    [Theory]
    [InlineData(0), InlineData(1), InlineData(2), InlineData(4)]
    public void Picked_is_louder_than_hammered_and_that_louder_than_slid(int tone)
    {
        double Second(NoteStyle? style) =>
            Loud(Sound(Instrument.All[tone], Step(NoteDuration.Eighth, 3, 5), Step(NoteDuration.Quarter, 3, 7, style)), 0.26, 0.32);
        var (picked, hammered, slid) = (Second(null), Second(new NoteStyle(Legato: true)), Second(new NoteStyle(Legato: true, SlideFrom: -2)));
        Assert.True(picked > hammered * 1.2, $"{picked} {hammered} {slid}");
        Assert.True(hammered > slid, $"{picked} {hammered} {slid}");
        Assert.True(slid > picked * 0.15, $"{picked} {hammered} {slid}");
    }

    [Fact]
    public void A_slide_after_a_long_note_is_still_heard()
    {
        var x = Sound(new SteelAcoustic(), Step(NoteDuration.Whole, 5, 12), Step(NoteDuration.Quarter, 5, 14, new NoteStyle(Legato: true, SlideFrom: -2)));
        Assert.True(Loud(x, 2.02, 2.1) > Loud(x, 0, 0.05) * 0.1, $"{Loud(x, 2.02, 2.1)} {Loud(x, 0, 0.05)}");
        Assert.InRange(Pitch(x, 2.1), Note.FrequencyOfMidi(78) * 0.97, Note.FrequencyOfMidi(78) * 1.03);
    }

    [Theory]
    [InlineData(-1), InlineData(1)]
    public void A_slide_out_leaves_the_note_and_fades(int direction)
    {
        var plain = Sound(new CleanElectric(), Step(NoteDuration.Half, 2, 9), PhraseStep.Rest(NoteDuration.Quarter));
        var away = Sound(new CleanElectric(), Step(NoteDuration.Half, 2, 9, new NoteStyle(SlideOut: direction)), PhraseStep.Rest(NoteDuration.Quarter));
        var note = Note.FrequencyOfMidi(59);
        Assert.InRange(Pitch(away, 0.4), note * 0.97, note * 1.03);
        var end = Pitch(away, 0.9);
        Assert.True(direction < 0 ? end < note * 0.85 : end > note * 1.18, $"{end} {note}");
        Assert.True(Loud(away, 0.95, 0.99) < Loud(plain, 0.95, 0.99) * 0.6);
    }

    [Theory]
    [InlineData(-3), InlineData(3)]
    public void A_slide_from_nowhere_starts_below_or_above(int from)
    {
        var x = Sound(new CleanElectric(), Step(NoteDuration.Half, 2, 9, new NoteStyle(SlideFrom: from)));
        var note = Note.FrequencyOfMidi(59);
        var start = Pitch(x, 0.015);
        Assert.True(from < 0 ? start < note * 0.95 : start > note * 1.05, $"{start} {note}");
        Assert.InRange(Pitch(x, 0.3), note * 0.97, note * 1.03);
    }

    [Fact]
    public void Slides_out_come_back_from_guitar_pro_also_over_a_bar_line()
    {
        var phrase = new Phrase(
        [
            Step(NoteDuration.Quarter, 2, 9, new NoteStyle(SlideOut: -1)), Step(NoteDuration.Quarter, 2, 9, new NoteStyle(SlideOut: 1, SlideFrom: -3)),
            Step(NoteDuration.Quarter, 3, 5), Step(NoteDuration.Half, 3, 8, new NoteStyle(Legato: true, SlideFrom: -3, SlideOut: -1)),
            PhraseStep.Rest(NoteDuration.Quarter), Step(NoteDuration.Half, 3, 8),
        ]);
        using var zip = new ZipArchive(new MemoryStream(GuitarProExport.FromPhrase(phrase, "x", Tuning.Standard, 27)));
        using var reader = new StreamReader(zip.GetEntry("Content/score.gpif")!.Open());
        var back = GuitarProFile.FromXml(reader.ReadToEnd()).ToPhrase(0);
        var styles = back.Steps.Where(s => !s.IsRest).Select(s => (s.Tied, s.Notes[0].Style!.SlideOut, s.Notes[0].Style!.SlideFrom)).ToList();
        Assert.Equal([(false, -1, 0), (false, 1, -3), (false, 0, 0), (false, 0, -3), (true, -1, 0), (false, 0, 0)], styles);

        var played = new Recorder();
        back.Play(played);
        Assert.Equal([-1, 1, 0, -1, 0], played.Notes.Select(n => n.Style!.SlideOut)); // the tied note slides away at its very end
    }

    private sealed class Recorder : Core.Contracts.IAudioPlayer
    {
        public List<PlayedNote> Notes { get; } = [];
        public void PlayTone(double frequency, int durationMs) { }
        public void PlayTogether(IEnumerable<double> frequencies, int durationMs) { }
        public void PlayNotes(IReadOnlyList<PlayedNote> notes, int durationMs, Articulation? articulation) => Notes.AddRange(notes);
    }
}
