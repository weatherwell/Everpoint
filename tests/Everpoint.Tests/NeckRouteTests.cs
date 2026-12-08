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
        Assert.Equal(3, route.Steps.Count);
        var together = route.Steps[2].Notes;
        Assert.Equal(2, together.Count);
        Assert.Equal(semitones, together.Max(n => n.Midi) - together.Min(n => n.Midi));
    }
}
