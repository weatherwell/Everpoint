using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Exceptions;

namespace Everpoint.Tests;

/// <summary>Guitar Pro 3, 4, 5 (binary) and 6 (.gpx) files, read through the same path as Guitar Pro 7/8.</summary>
public class OldGuitarProTests
{
    private static string File(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", "GuitarPro", name);

    /// <summary>Everything about a track a player sees: rhythm, strings, frets, pitches and how each note is played.</summary>
    private static string Describe(GuitarProFile file, int track = 0)
    {
        var phrase = file.ToPhrase(track);
        static string Note(VoicingNote n)
        {
            var s = n.Style;
            var how = s is null ? "" : string.Concat(s.LetRing ? "R" : "", s.PalmMute ? "P" : "", s.Dead ? "X" : "",
                s.Staccato ? "." : "", s.Legato ? "h" : "", s.SlideFrom != 0 ? $"/{s.SlideFrom}" : "", s.SlideOut != 0 ? $"\\{s.SlideOut}" : "",
                s.Accent != 0 ? $"a{s.Accent}" : "", s.Harmonic != HarmonicKind.None ? $"H{s.Harmonic}{s.HarmonicShift}" : "");
            return $"{n.StringIndex}:{n.Fret}({n.Midi}){how}{(n.Technique?.Vibrato == true ? "~" : "")}";
        }
        return string.Join(" | ", phrase.Steps.Select(s => $"{s.Duration}{(s.Tied ? "T" : "")}[{string.Join(" ", s.Notes.Select(Note))}]"))
               + " / " + string.Join(" ", phrase.Bars.Select(b => $"{b.Numerator}/{b.Denominator}"));
    }

    [Theory]
    [InlineData("notes.gp3")]
    [InlineData("notes.gp4")]
    [InlineData("notes.gp5")]
    public void The_same_song_reads_the_same_in_every_format(string name) =>
        Assert.Equal(Describe(GuitarProFile.Open(File("notes.gpx"))), Describe(GuitarProFile.Open(File(name))));

    [Theory]
    [InlineData("notes.gp3")]
    [InlineData("notes.gpx")]
    public void Tracks_keep_their_tuning_and_kind(string name)
    {
        var track = Assert.Single(GuitarProFile.Open(File(name)).Tracks);
        Assert.True(track.IsSixStringGuitar);
        Assert.True(track.IsStandardTuning);
    }

    [Theory]
    [InlineData("effects.gp5")]
    [InlineData("effects.gpx")]
    public void Effects_are_kept(string name)
    {
        var notes = GuitarProFile.Open(File(name)).ToPhrase(0).Steps.SelectMany(s => s.Notes).ToList();
        Assert.Contains(notes, n => n.Style?.Dead == true);
        Assert.Contains(notes, n => n.Style?.Accent == -1); // ghost note
        Assert.Contains(notes, n => n.Style?.Accent == 1);
        Assert.Contains(notes, n => n.Style?.LetRing == true);
        Assert.Contains(notes, n => n.Style?.PalmMute == true);
        Assert.Contains(notes, n => n.Style?.Staccato == true);
        Assert.Contains(notes, n => n.Style?.Legato == true);
        Assert.Contains(notes, n => n.Style?.SlideFrom < 0);
        Assert.Contains(notes, n => n.Style?.SlideOut != 0);
        Assert.Contains(notes, n => n.Style?.Harmonic == HarmonicKind.Natural);
        Assert.Contains(notes, n => n.Style?.Harmonic == HarmonicKind.Artificial);
        Assert.Contains(notes, n => n.Technique?.Vibrato == true);
        // a full bend: a whole tone up
        Assert.Contains(notes, n => n.Technique?.Curve is { } curve && curve.Max(p => p.Semitones) == 2);
    }

    [Fact]
    public void Guitar_Pro_3_keeps_what_it_can_write()
    {
        var notes = GuitarProFile.Open(File("effects.gp3")).ToPhrase(0).Steps.SelectMany(s => s.Notes).ToList();
        Assert.Contains(notes, n => n.Style?.Dead == true);
        Assert.Contains(notes, n => n.Style?.LetRing == true);
        Assert.Contains(notes, n => n.Style?.Harmonic == HarmonicKind.Natural);
        Assert.Contains(notes, n => n.Technique?.Curve is { Count: > 0 });
    }

    [Theory]
    [InlineData("repeat-close-multi.gp5")]
    [InlineData("repeat-close-multi.gpx")]
    public void Repeats_are_played_as_written(string name)
    {
        var file = GuitarProFile.Open(File(name));
        Assert.Equal(3, file.BarCount);
        // two bars played four times, then the last one
        Assert.Equal(9, file.ToPhrase(0).Bars.Count);
    }

    [Fact]
    public void Title_and_artist_are_read()
    {
        var file = GuitarProFile.Open(File("score-info.gp5"));
        Assert.Equal("Title", file.Title);
        Assert.Equal("Artist", file.Artist);
    }

    [Fact]
    public void Old_formats_are_offered_when_choosing_a_file() =>
        Assert.Equal([".gp", ".gpx", ".gp5", ".gp4", ".gp3"], GuitarProFile.Extensions);

    [Fact]
    public void A_damaged_old_file_is_refused_politely()
    {
        var bytes = System.IO.File.ReadAllBytes(File("notes.gp5"));
        var path = Path.Combine(Path.GetTempPath(), $"everpoint-damaged-{Guid.NewGuid():N}.gp5");
        System.IO.File.WriteAllBytes(path, bytes[..200]);
        try { Assert.Throws<StorageException>(() => GuitarProFile.Open(path)); }
        finally { System.IO.File.Delete(path); }
    }
}
