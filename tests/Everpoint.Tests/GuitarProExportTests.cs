using System.IO.Compression;
using Everpoint.Core.Export;
using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Xunit;

namespace Everpoint.Tests;

/// <summary>What is exported to .gp is read back with our own importer.</summary>
public class GuitarProExportTests
{
    private static readonly Fretboard Board = new();

    internal static GuitarProFile Open(byte[] gp)
    {
        var path = Path.Combine(Path.GetTempPath(), $"everpoint-{Guid.NewGuid():N}.gp");
        File.WriteAllBytes(path, gp);
        try { return GuitarProFile.Open(path); }
        finally { File.Delete(path); }
    }

    private static PhraseStep Step(NoteDuration duration, int stringIndex, int fret, NoteStyle? style = null, Articulation? technique = null) =>
        new(duration, [new VoicingNote(stringIndex, fret, Board.GetMidiAt(stringIndex, fret), style)], Technique: technique);

    /// <summary>Duration, tie, notes with their styles.</summary>
    private static string Text(PhraseStep s) =>
        $"{s.Duration} {(s.Tied ? "tied " : "")}{string.Join(" ", s.Notes.Select(n => $"{n.StringIndex}:{n.Fret}={n.Midi} {string.Join("+", (n.Style ?? new()).Marks)}"))}".Trim();

    private static void SameSteps(Phrase expected, Phrase actual) => Assert.Equal(expected.Steps.Select(Text), actual.Steps.Select(Text));

    [Fact]
    public void Own_phrase_comes_back_as_it_was()
    {
        var phrase = new Phrase(
        [
            Step(NoteDuration.Eighth.Triplet(), 5, 5), Step(NoteDuration.Eighth.Triplet(), 5, 8), Step(NoteDuration.Eighth.Triplet(), 4, 5),
            Step(NoteDuration.Quarter.Dotted(), 3, 7, new NoteStyle(PalmMute: true, Accent: 1)), Step(NoteDuration.Eighth, 3, 9, new NoteStyle(Legato: true)),
            PhraseStep.Rest(NoteDuration.Quarter),
            PhraseStep.Rest(NoteDuration.Half).Toggle(Board, 0, 0).Toggle(Board, 1, 2).Toggle(Board, 2, 2), Step(NoteDuration.Half, 5, 12, new NoteStyle(HarmonicShift: 0, LetRing: true)),
        ], 133).SetTied(7, false);
        var file = Open(GuitarProExport.FromPhrase(phrase, "Моя <фраза> & riff", Tuning.Presets[1], 25));

        Assert.Equal("Моя <фраза> & riff", file.Title);
        Assert.Equal(133, file.Tempo);
        Assert.True(file.Tracks[0].IsSixStringGuitar);
        Assert.Equal(Tuning.Presets[1].OpenStringsMidi, file.Tracks[0].Tuning);
        var back = file.ToPhrase(0);
        SameSteps(phrase, back);
        Assert.Equal(["4/4", "4/4"], back.Bars!.Select(b => b.ToString()));
    }

    [Fact]
    public void Notes_over_a_bar_line_are_split_with_a_tie()
    {
        var phrase = new Phrase([Step(NoteDuration.Half.Dotted(), 4, 5), Step(NoteDuration.Half, 4, 7), Step(NoteDuration.Quarter, 4, 8)]);
        var back = Open(GuitarProExport.FromPhrase(phrase, "x", Tuning.Standard, 27)).ToPhrase(0);
        Assert.Equal(["3/4 4:5=64", "1/4 4:7=66", "1/4 tied 4:7=66", "1/4 4:8=67", "1/2"], back.Steps.Select(Text));
    }

    [Fact]
    public void Bends_vibrato_slides_and_harmonics_come_back()
    {
        var phrase = new Phrase(
        [
            Step(NoteDuration.Quarter, 3, 7, technique: new Articulation(2)), Step(NoteDuration.Quarter, 3, 7, technique: new Articulation(3, Release: true, Vibrato: true)),
            Step(NoteDuration.Quarter, 4, 5), Step(NoteDuration.Quarter, 4, 8, new NoteStyle(SlideFrom: -3)),
            Step(NoteDuration.Quarter, 2, 12, new NoteStyle(SlideFrom: 3)), Step(NoteDuration.Quarter, 1, 7, new NoteStyle(HarmonicShift: 12, Harmonic: HarmonicKind.Natural)),
            Step(NoteDuration.Half, 1, 3, new NoteStyle(HarmonicShift: 24, Staccato: true, Accent: -1, Harmonic: HarmonicKind.Pinch)),
        ]);
        var back = Open(GuitarProExport.FromPhrase(phrase, "x", Tuning.Standard, 27)).ToPhrase(0);
        SameSteps(phrase, back);
        Assert.Equal("↑full", back.Steps[0].Notes[0].Technique!.Mark);
        Assert.Equal("↑1½↓ ~", back.Steps[1].Notes[0].Technique!.Mark);
        Assert.Equal([-3, 3], new[] { 3, 4 }.Select(i => back.Steps[i].Notes[0].Style!.SlideFrom));
        Assert.Equal([12, 24], new[] { 5, 6 }.Select(i => back.Steps[i].Notes[0].Style!.HarmonicShift));
        Assert.Equal(-1, back.Steps[6].Notes[0].Style!.Accent);
    }

    [Fact]
    public void Open_strings_stay_straight_next_to_a_bent_note()
    {
        var chord = PhraseStep.Rest(NoteDuration.Whole).Toggle(Board, 5, 0).Toggle(Board, 4, 8) with { Technique = new Articulation(2) };
        var gp = GuitarProExport.FromPhrase(new Phrase([chord]), "x", Tuning.Standard, 27);
        using var zip = new ZipArchive(new MemoryStream(gp));
        using var reader = new StreamReader(zip.GetEntry("Content/score.gpif")!.Open());
        Assert.Equal(1, reader.ReadToEnd().Split("\"Bended\"").Length - 1);
        Assert.Null(new Phrase([Step(NoteDuration.Whole, 5, 0, technique: new Articulation(Vibrato: true))]).Steps[0].Notes[0].Technique);
    }

    // ---- An imported song ----

    private static readonly string Song = GuitarProTests.Gpif;

    [Fact]
    public void Untouched_song_keeps_its_score()
    {
        var song = GuitarProFile.FromXml(Song);
        var back = Open(GuitarProExport.FromSong(song, 0, song.ToPhrase(0), Tuning.Standard));
        Assert.Equal(song.Root.Element("MasterBars")!.ToString(), back.Root.Element("MasterBars")!.ToString());
        Assert.Equal(song.Root.Element("Bars")!.ToString(), back.Root.Element("Bars")!.ToString());
        SameSteps(song.ToPhrase(0), back.ToPhrase(0));
    }

    [Fact]
    public void Edited_bar_is_rewritten_and_the_rest_is_left_alone()
    {
        var song = GuitarProFile.FromXml(Song);
        var phrase = song.ToPhrase(0);
        var edited = phrase.Replace(0, phrase.Steps[0].Toggle(Board, 1, 4));
        var back = Open(GuitarProExport.FromSong(song, 0, edited, Tuning.Standard));
        SameSteps(edited, back.ToPhrase(0));
        Assert.Equal(song.Title, back.Title);
        var bars = back.Root.Element("MasterBars")!.Elements("MasterBar").Select(b => b.Element("Bars")!.Value).ToList();
        Assert.NotEqual("0 1", bars[0]);
        Assert.Equal(["2 1", "3 1"], bars.Skip(1));
        // the steps that didn't change keep their own beats, the grace note included
        var voice = back.Root.Element("Voices")!.Elements("Voice").Last().Element("Beats")!.Value.Split(' ');
        Assert.Equal(["1", "2", "3", "4"], voice.Skip(1).Take(4));
    }

    [Fact]
    public void New_tempo_and_tuning_and_extra_bars_are_written()
    {
        var song = GuitarProFile.FromXml(Song);
        var phrase = song.ToPhrase(0);
        var longer = Retuning.Apply(phrase.Insert(phrase.Steps.Count, Step(NoteDuration.Whole, 2, 5)).WithTempo(192), Tuning.Presets[1], 24);
        var back = Open(GuitarProExport.FromSong(song, 0, longer, Tuning.Presets[1]));
        Assert.Equal(192, back.Tempo);
        Assert.Equal(Tuning.Presets[1].OpenStringsMidi, back.Tracks[0].Tuning);
        var result = back.ToPhrase(0);
        Assert.Equal(["4/4", "3/4", "6/8", "6/8", "6/8"], result.Bars!.Select(b => b.ToString()));
        Assert.Equal(288, result.TempoAt(2), 6); // 144 of 96 BPM in the file, twice as fast now
        Assert.Equal(2, result.Steps[0].Notes[0].Fret); // low E on a string tuned down to D
    }

    private static readonly string Repeated = Song
        .Replace("<Time>4/4</Time>", "<Time>4/4</Time><Repeat start=\"true\" end=\"false\" count=\"0\"/>")
        .Replace("<Time>3/4</Time>", "<Time>3/4</Time><Repeat start=\"false\" end=\"true\" count=\"2\"/>");

    [Fact]
    public void Repeats_stay_when_every_pass_is_the_same_and_are_written_out_when_not()
    {
        var song = GuitarProFile.FromXml(Repeated);
        var phrase = song.ToPhrase(0);
        var inBar = song.ReadBars(0).Take(2).Sum(b => b.Steps.Count);

        var once = phrase.Replace(0, phrase.Steps[0].Toggle(Board, 1, 4));
        var back = Open(GuitarProExport.FromSong(song, 0, once, Tuning.Standard));
        Assert.Equal(5, back.BarCount);
        SameSteps(once, back.ToPhrase(0));
        Assert.Equal(phrase.Bars!.Select(b => b.TempoScale), back.ToPhrase(0).Bars!.Select(b => b.TempoScale));

        var both = once.Replace(inBar, once.Steps[inBar].Toggle(Board, 1, 4));
        back = Open(GuitarProExport.FromSong(song, 0, both, Tuning.Standard));
        Assert.Equal(3, back.BarCount);
        SameSteps(both, back.ToPhrase(0));
    }

    [Theory]
    [InlineData(5, 8)]
    [InlineData(1, 5)]
    [InlineData(3, 7)]
    [InlineData(11, 24)]
    [InlineData(9, 16)]
    public void Any_length_is_written_exactly(int numerator, int denominator)
    {
        var sum = GuitarProExport.NoteValues(new Fraction(numerator, denominator)).Aggregate(Fraction.Zero, (total, v) =>
        {
            var i = Array.IndexOf(["Whole", "Half", "Quarter", "Eighth", "16th", "32nd", "64th", "128th"], v.Name);
            return total + new Fraction(((2L << v.Dots) - 1) * v.Den, (1L << (i + v.Dots)) * v.Num);
        });
        Assert.Equal(new Fraction(numerator, denominator), sum);
    }
}
