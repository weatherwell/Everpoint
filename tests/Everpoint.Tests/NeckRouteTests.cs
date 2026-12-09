using Everpoint.Core.Model;
using Xunit;

namespace Everpoint.Tests;

public class NeckRouteTests
{
    private static readonly Fretboard Board = new();

    [Fact]
    public void A_scale_goes_up_note_by_note_from_its_lowest_root_to_the_octave()
    {
        var scale = new Scale(NoteNames.Parse("A"), ScaleType.NaturalMinor);
        var route = NeckRoute.For(Board, scale, scale.GetPositions(Board));
        Assert.Equal(8, route.Steps.Count);
        var midis = route.Steps.Select(s => Assert.Single(s.Notes).Midi).ToList();
        Assert.Equal(midis.OrderBy(m => m), midis);
        Assert.Equal(12, midis[^1] - midis[0]);
        Assert.All(route.Steps.SelectMany(s => s.Notes), n => Assert.Equal(Board.GetMidiAt(n.StringIndex, n.Fret), n.Midi));
    }

    [Fact]
    public void A_chord_is_one_strum_with_one_note_per_string_from_the_thickest()
    {
        var chord = new Chord(NoteNames.Parse("C"), ChordQuality.Major);
        var route = NeckRoute.For(Board, chord, chord.GetPositions(Board));
        var step = Assert.Single(route.Steps);
        Assert.True(step.Notes.Count >= 3);
        Assert.Equal(step.Notes.Select(n => n.StringIndex).Distinct().Count(), step.Notes.Count);
        Assert.Equal(step.Notes.Select(n => n.StringIndex).OrderBy(i => i), step.Notes.Select(n => n.StringIndex));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    public void An_interval_puts_its_two_notes_on_different_strings_so_both_ring_together(int semitones)
    {
        var interval = new Interval(NoteNames.Parse("A"), semitones);
        var route = NeckRoute.For(Board, interval, interval.GetPositions(Board));
        var together = Assert.Single(route.Steps).Notes;
        Assert.Equal(2, together.Count);
        Assert.Equal(semitones, together.Max(n => n.Midi) - together.Min(n => n.Midi));
    }

    /// <summary>Any root on any string, the open ones too: two notes the right distance apart on two strings, both shown.</summary>
    [Fact]
    public void Every_interval_can_be_played_from_every_root()
    {
        for (var root = 0; root < 12; root++)
            for (var semitones = 1; semitones <= 12; semitones++)
            {
                var interval = new Interval(root, semitones);
                var shapes = ShapeCatalog.For(interval).Select(s => (s.Label, Shown: s.Positions(Board, interval)))
                    .Append(("whole neck", Shown: interval.GetPositions(Board)));
                foreach (var (label, shown) in shapes)
                {
                    var at = $"{interval.Name}, {label}";
                    var notes = NeckRoute.For(Board, interval, shown).Steps.Single().Notes;
                    Assert.True(notes.Count == 2 && notes[0].StringIndex != notes[1].StringIndex, at);
                    Assert.True(Math.Abs(notes[0].Midi - notes[1].Midi) == semitones, at);
                    Assert.True(notes.Any(n => n.Fret == 0) || Math.Abs(notes[0].Fret - notes[1].Fret) <= 5, at);
                    Assert.All(notes, n => Assert.True(shown.Any(p => p.StringIndex == n.StringIndex && p.Fret == n.Fret), at));
                }
            }
    }

    [Fact]
    public void Theory_switches_shape_what_is_played()
    {
        Phrase Route(MusicElement e, bool arpeggio = false, bool reversed = false, bool looped = false) =>
            NeckRoute.ForTheory(Board, e, e.GetPositions(Board), arpeggio, reversed, looped, 90);
        var interval = new Interval(9, 7);
        Assert.Single(Route(interval).Steps);
        Assert.Equal(2, Route(interval, arpeggio: true).Steps.Count);

        var scale = new Scale(9, ScaleType.MinorPentatonic);
        var up = Route(scale).Steps.Select(s => s.Notes[0].Midi).ToList();
        Assert.Equal(Enumerable.Reverse(up), Route(scale, reversed: true).Steps.Select(s => s.Notes[0].Midi));
        Assert.Equal(up, Route(scale, arpeggio: true).Steps.Select(s => s.Notes[0].Midi));
        Assert.Equal(90, Route(scale).Tempo);

        var chord = new Chord(9, ChordQuality.Minor);
        var strum = Route(chord, reversed: true, looped: true).Steps.Single().Strummed.Select(n => n.StringIndex).ToList();
        Assert.Equal(strum.OrderDescending(), strum); // an upstroke
        Assert.Equal(90, Route(chord, looped: true).Tempo);
        Assert.Single(Route(new Note(9), arpeggio: true, reversed: true, looped: true).Steps);
    }
}

public class PowerChordShapeTests
{
    [Theory]
    [InlineData(0, 8)]  // G#5 from the 6th string, 4th fret
    [InlineData(2, 9)]  // A5 from the 4th string: the octave crosses to the B string
    public void A_power_chord_shape_is_root_fifth_and_octave_on_three_strings(int rootString, int root)
    {
        var board = new Fretboard();
        var positions = new RootWindowShape(rootString).Positions(board, new Chord(root, ChordQuality.Power));
        Assert.Equal([rootString, rootString + 1, rootString + 2], positions.Select(p => p.StringIndex));
        var midis = positions.Select(p => board.GetMidiAt(p.StringIndex, p.Fret)).ToList();
        Assert.Equal([7, 12], [midis[1] - midis[0], midis[2] - midis[0]]);
    }
}
