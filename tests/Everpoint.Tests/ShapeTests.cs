using Everpoint.App.ViewModels;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

public class ShapeTests
{
    private readonly Fretboard _board = new(fretCount: 24);

    private static string Frets(IEnumerable<FretPosition> positions) =>
        string.Join(" | ", positions.GroupBy(p => p.StringIndex).OrderBy(g => g.Key)
            .Select(g => string.Join(",", g.Select(p => p.Fret))));

    [Fact]
    public void G_major_3nps_pattern_1_is_the_textbook_shape()
    {
        var shape = new NotesPerStringShape(0, 3).Positions(_board, new Scale(7, ScaleType.Major));
        // low E … high e
        Assert.Equal("3,5,7 | 3,5,7 | 4,5,7 | 4,5,7 | 5,7,8 | 5,7,8", Frets(shape));
        Assert.Equal(18, shape.Count);
    }

    [Fact]
    public void Every_3nps_pattern_has_three_notes_on_each_string_and_only_scale_notes()
    {
        var scale = new Scale(9, ScaleType.NaturalMinor);
        foreach (var shape in ShapeCatalog.For(scale))
        {
            var positions = shape.Positions(_board, scale);
            Assert.All(positions.GroupBy(p => p.StringIndex), g => Assert.Equal(3, g.Count()));
            Assert.All(positions, p => Assert.Contains(p.PitchClass, scale.GetPitchClasses()));
        }
        Assert.Equal(7, ShapeCatalog.For(scale).Count);
    }

    [Fact]
    public void A_minor_pentatonic_box_1_is_the_classic_box()
    {
        var shape = new NotesPerStringShape(0, 2).Positions(_board, new Scale(9, ScaleType.MinorPentatonic));
        Assert.Equal("5,8 | 5,7 | 5,7 | 5,7 | 5,8 | 5,8", Frets(shape));
    }

    [Fact]
    public void Pentatonic_has_five_boxes_that_cover_the_neck_in_order()
    {
        var scale = new Scale(9, ScaleType.MinorPentatonic);
        var lowestFrets = ShapeCatalog.For(scale).Select(s => s.Positions(_board, scale).Min(p => p.Fret)).ToList();
        Assert.Equal(5, lowestFrets.Count);
        Assert.Equal([5, 7, 9, 0, 2], lowestFrets); // box 1 at 5th fret, then up the neck (box 4 wraps to the nut)
    }

    [Fact]
    public void Blues_box_adds_the_blue_note()
    {
        var blues = new Scale(9, ScaleType.Blues);
        var shape = ShapeCatalog.For(blues)[0].Positions(_board, blues);
        Assert.Contains(shape, p => p is { StringIndex: 1, Fret: 6 });  // E♭ on the A string
        Assert.Contains(shape, p => p is { StringIndex: 3, Fret: 8 });  // E♭ on the G string
        Assert.Equal(14, shape.Count); // 12 box notes + 2 blue notes, like the textbook box
        Assert.All(shape, p => Assert.Contains(p.PitchClass, blues.GetPitchClasses()));
    }

    [Fact]
    public void A_minor_with_root_on_6th_string_is_the_barre_chord_area_at_fret_5()
    {
        var am = new Chord(9, ChordQuality.Minor);
        var shape = new RootWindowShape(0).Positions(_board, am);
        Assert.Equal(5, shape.Where(p => p.StringIndex == 0).Min(p => p.Fret));
        Assert.All(shape, p => Assert.InRange(p.Fret, 4, 7)); // a four-fret window: one finger per fret
        // the barre shape 5-7-7-5-5-5 is inside
        foreach (var (s, f) in new[] { (0, 5), (1, 7), (2, 7), (3, 5), (4, 5), (5, 5) })
            Assert.Contains(shape, p => p.StringIndex == s && p.Fret == f);
    }

    [Fact]
    public void Root_on_5th_string_leaves_the_6th_string_out()
    {
        var shape = new RootWindowShape(1).Positions(_board, new Chord(0, ChordQuality.Major));
        Assert.DoesNotContain(shape, p => p.StringIndex == 0);
        Assert.Contains(shape, p => p is { StringIndex: 1, Fret: 3, Degree: "1" });
    }

    [Fact]
    public void Labels_use_guitarist_string_numbers()
    {
        Assert.Equal("6th string", new RootWindowShape(0).Label);
        Assert.Equal("3rd string", new RootWindowShape(3).Label);
        Assert.Equal("3NPS pattern", ShapeCatalog.Title(new Scale(0, ScaleType.Major)));
        Assert.Single(ShapeCatalog.For(new Note("A")));
    }

    [Fact]
    public void A_chord_shape_on_the_neck_has_one_note_per_string()
    {
        var vm = new Everpoint.App.ViewModels.MainViewModel();
        vm.BuildFrom(9, Everpoint.App.ViewModels.BuildMode.Chord, ChordQuality.Major);
        vm.Extensions.First(c => c.Extension == ChordExtension.MajorSeventh).IsChecked = true;
        vm.IsolateShape = true;
        vm.SelectedShape = vm.ShapeOptions[1];   // root on the 5th string

        var dots = vm.Dots.Select(d => (d.StringIndex, d.Fret)).OrderBy(d => d.StringIndex).ToList();
        Assert.Equal(dots.Count, dots.Select(d => d.StringIndex).Distinct().Count());   // never two notes on one string
        Assert.Equal([(1, 0), (2, 2), (3, 1), (4, 2), (5, 0)], dots);                     // Amaj7: x02120
    }

    [Fact]
    public void An_isolated_interval_is_the_two_notes_that_play()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Interval, IsolateShape = true };
        foreach (var size in vm.IntervalSizes)
            for (var root = 0; root < 12; root++)
            {
                vm.SelectedInterval = size;
                vm.Root = root;
                Assert.Equal(4, vm.ShapeOptions.Count); // root on the 6th…3rd string
                foreach (var shape in vm.ShapeOptions)
                {
                    vm.SelectedShape = shape;
                    Assert.Equal(2, vm.Dots.Count);
                    var shown = shape.Shape.Positions(vm.Board, vm.Current);
                    var played = NeckRoute.For(vm.Board, vm.Current, shown).Steps.Single().Notes;
                    Assert.Equal(vm.Dots.Select(d => (d.StringIndex, d.Fret)).Order(), played.Select(n => (n.StringIndex, n.Fret)).Order());
                }
            }
    }

    [Fact]
    public void An_isolated_note_is_one_place_on_the_sixth_string()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Note, Root = 9 };
        Assert.True(vm.Dots.Count > 1);
        vm.IsolateShape = true;
        var dot = Assert.Single(vm.Dots);
        Assert.Equal((0, 5), (dot.StringIndex, dot.Fret));
        Assert.False(vm.IsShapePickerVisible);
        var played = NeckRoute.For(vm.Board, vm.Current, vm.ShapeOptions[0].Shape.Positions(vm.Board, vm.Current));
        Assert.Equal((0, 5), (played.Steps.Single().Notes[0].StringIndex, played.Steps.Single().Notes[0].Fret));
    }
}
