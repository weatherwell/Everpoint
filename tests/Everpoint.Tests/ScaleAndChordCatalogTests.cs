using Everpoint.App.ViewModels;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

/// <summary>The big catalogue of scales and chords: spellings, names, shapes and the pickers.</summary>
public class ScaleAndChordCatalogTests
{
    public static TheoryData<ScaleType> AllScales() => new(Enum.GetValues<ScaleType>());

    [Theory]
    [InlineData("1", 0)]
    [InlineData("♭3", 3)]
    [InlineData("♯4", 6)]
    [InlineData("♭5", 6)]
    [InlineData("𝄫7", 9)]
    [InlineData("♭♭7", 9)]
    [InlineData("♮6", 9)]
    [InlineData("9", 14)]
    [InlineData("♯11", 18)]
    [InlineData("b13", 20)]
    public void Written_degrees_become_semitones(string degree, int semitones) =>
        Assert.Equal(semitones, Degrees.Semitones(degree));

    [Theory]
    [InlineData("♯4", 6, 4)] // a raised 4th is coloured as a 4, not as a ♭5
    [InlineData("♭5", 6, 5)]
    [InlineData("♯9", 3, 2)]
    [InlineData("13", 9, 6)]
    [InlineData("𝄫7", 9, 7)]
    [InlineData("", 7, 5)] // no label: by semitones
    public void Dot_colour_follows_the_written_degree(string label, int semitones, int number) =>
        Assert.Equal(number, Degrees.Number(label, semitones));

    [Fact]
    public void There_are_dozens_of_scales_in_every_family()
    {
        Assert.True(Enum.GetValues<ScaleType>().Length >= 38);
        foreach (var family in Enum.GetValues<ScaleFamily>())
            Assert.Contains(Enum.GetValues<ScaleType>(), t => t.Family() == family);
    }

    [Theory]
    [MemberData(nameof(AllScales))]
    public void Every_scale_has_a_spelling_with_one_label_per_note(ScaleType type)
    {
        var spec = type.Spec();
        Assert.Equal(spec.Formula.Count, spec.DegreeLabels.Count);
        Assert.Equal("1", spec.DegreeLabels[0]);
        Assert.False(string.IsNullOrWhiteSpace(type.Mood()));
    }

    [Fact]
    public void Modes_of_a_parent_scale_are_its_rotations()
    {
        static int[] Rotate(IReadOnlyList<int> f, int k) =>
            f.Skip(k).Concat(f.Take(k)).Select(x => (x - f[k] + 12) % 12).ToArray();

        ScaleType[][] families =
        [
            [ScaleType.Major, ScaleType.Dorian, ScaleType.Phrygian, ScaleType.Lydian, ScaleType.Mixolydian, ScaleType.NaturalMinor, ScaleType.Locrian],
            [ScaleType.MelodicMinor, ScaleType.DorianFlat2, ScaleType.LydianAugmented, ScaleType.LydianDominant, ScaleType.MixolydianFlat6, ScaleType.LocrianNatural2, ScaleType.Altered],
            [ScaleType.HarmonicMinor, ScaleType.LocrianNatural6, ScaleType.IonianSharp5, ScaleType.DorianSharp4, ScaleType.PhrygianDominant, ScaleType.LydianSharp2, ScaleType.Ultralocrian],
        ];
        foreach (var modes in families)
            for (var k = 0; k < 7; k++)
                Assert.Equal(Rotate(modes[0].Formula(), k), modes[k].Formula());
    }

    [Theory]
    [InlineData(ScaleType.Lydian, 6, "♯4")]
    [InlineData(ScaleType.Altered, 3, "♯2")]
    [InlineData(ScaleType.WholeTone, 8, "♯5")]
    [InlineData(ScaleType.Ultralocrian, 9, "♭♭7")]
    [InlineData(ScaleType.Locrian, 6, "♭5")]
    public void Degrees_are_named_as_the_scale_is_spelled(ScaleType type, int semitones, string label) =>
        Assert.Equal(label, new Scale(0, type).GetDegreeLabel(semitones));

    [Theory]
    [MemberData(nameof(AllScales))]
    public void Every_scale_has_playable_shapes(ScaleType type)
    {
        var scale = new Scale(4, type);
        var shapes = ShapeCatalog.For(scale);
        Assert.NotEmpty(shapes);
        var board = new Fretboard(fretCount: 24);
        foreach (var shape in shapes)
        {
            var positions = shape.Positions(board, scale);
            Assert.True(positions.Count >= 2 * board.StringCount, $"{shape.Label}: {positions.Count} notes");
            Assert.All(positions, p => Assert.Contains(p.PitchClass, scale.GetPitchClasses()));
        }
    }

    [Fact]
    public void Major_blues_box_is_the_major_pentatonic_plus_the_minor_third()
    {
        var scale = new Scale(7, ScaleType.MajorBlues); // G
        var notes = ShapeCatalog.For(scale)[0].Positions(new Fretboard(fretCount: 24), scale).Select(p => p.PitchClass).ToHashSet();
        Assert.True(notes.SetEquals(scale.GetPitchClasses()));
    }

    [Theory]
    [InlineData(ChordQuality.Major, "", new ChordExtension[0])]
    [InlineData(ChordQuality.Major, "7", new[] { ChordExtension.Seventh })]
    [InlineData(ChordQuality.Major, "add9", new[] { ChordExtension.Ninth })]
    [InlineData(ChordQuality.Major, "9", new[] { ChordExtension.Seventh, ChordExtension.Ninth })]
    [InlineData(ChordQuality.Major, "maj9", new[] { ChordExtension.MajorSeventh, ChordExtension.Ninth })]
    [InlineData(ChordQuality.Major, "13", new[] { ChordExtension.Seventh, ChordExtension.Ninth, ChordExtension.Thirteenth })]
    [InlineData(ChordQuality.Major, "6/9", new[] { ChordExtension.Sixth, ChordExtension.Ninth })]
    [InlineData(ChordQuality.Major, "7♯9", new[] { ChordExtension.Seventh, ChordExtension.SharpNinth })]
    [InlineData(ChordQuality.Major, "7♭9♯9", new[] { ChordExtension.Seventh, ChordExtension.SharpNinth, ChordExtension.FlatNinth })]
    [InlineData(ChordQuality.Major, "add♯11", new[] { ChordExtension.SharpEleventh })]
    [InlineData(ChordQuality.Minor, "m(maj7)", new[] { ChordExtension.MajorSeventh })]
    [InlineData(ChordQuality.Minor, "madd9", new[] { ChordExtension.Ninth })]
    [InlineData(ChordQuality.Minor, "m11", new[] { ChordExtension.Seventh, ChordExtension.Ninth, ChordExtension.Eleventh })]
    [InlineData(ChordQuality.Diminished, "m7♭5", new[] { ChordExtension.Seventh })]
    [InlineData(ChordQuality.Diminished, "dim7", new[] { ChordExtension.Sixth })]
    [InlineData(ChordQuality.Augmented, "aug7", new[] { ChordExtension.Seventh })]
    [InlineData(ChordQuality.Sus4, "7sus4", new[] { ChordExtension.Seventh })]
    [InlineData(ChordQuality.Sus2, "sus2", new ChordExtension[0])]
    [InlineData(ChordQuality.Power, "5", new ChordExtension[0])]
    public void Chord_symbols_are_written_the_way_guitarists_read_them(ChordQuality quality, string symbol, ChordExtension[] extensions) =>
        Assert.Equal(symbol, new Chord(0, quality, extensions).Symbol);

    [Fact]
    public void Dim7_and_half_diminished_have_the_right_notes()
    {
        Assert.Equal([0, 3, 6, 9], new Chord(0, ChordQuality.Diminished, ChordExtension.Sixth).GetPitchClasses());
        Assert.Equal("♭♭7", new Chord(0, ChordQuality.Diminished, ChordExtension.Sixth).GetDegreeLabel(9));
        Assert.Equal([0, 3, 6, 10], new Chord(0, ChordQuality.Diminished, ChordExtension.Seventh).GetPitchClasses());
        Assert.Equal("♯5", new Chord(0, ChordQuality.Augmented).GetDegreeLabel(8));
    }

    [Fact]
    public void Power_chord_is_root_and_fifth_only()
    {
        var power = new Chord(4, ChordQuality.Power);
        Assert.Equal("E5", power.Name);
        Assert.Equal([4, 11], power.GetPitchClasses());
        Assert.Throws<IncompatibleExtensionException>(() => power.AddExtension(ChordExtension.Seventh));
    }

    [Theory]
    [InlineData(ChordQuality.Major, ChordExtension.Ninth, ChordExtension.FlatNinth)]
    [InlineData(ChordQuality.Major, ChordExtension.Ninth, ChordExtension.SharpNinth)]
    [InlineData(ChordQuality.Major, ChordExtension.Eleventh, ChordExtension.SharpEleventh)]
    [InlineData(ChordQuality.Major, ChordExtension.Thirteenth, ChordExtension.FlatThirteenth)]
    public void Natural_and_altered_tension_cannot_be_combined(ChordQuality quality, ChordExtension a, ChordExtension b)
    {
        var chord = new Chord(0, quality, a);
        Assert.Throws<IncompatibleExtensionException>(() => chord.AddExtension(b));
        Assert.Equal([a], chord.Extensions); // rolled back
    }

    [Theory]
    [InlineData(ChordQuality.Minor, ChordExtension.SharpNinth)] // = ♭3
    [InlineData(ChordQuality.Diminished, ChordExtension.SharpEleventh)] // = ♭5
    [InlineData(ChordQuality.Augmented, ChordExtension.FlatThirteenth)] // = ♯5
    [InlineData(ChordQuality.Sus4, ChordExtension.Eleventh)] // = 4
    public void An_extension_that_repeats_a_chord_note_is_rejected(ChordQuality quality, ChordExtension extension) =>
        Assert.Throws<IncompatibleExtensionException>(() => new Chord(0, quality, extension));

    [Theory]
    [InlineData("b9", ChordExtension.FlatNinth)]
    [InlineData("#11", ChordExtension.SharpEleventh)]
    [InlineData("♭13", ChordExtension.FlatThirteenth)]
    public void Altered_symbols_parse(string symbol, ChordExtension expected) =>
        Assert.Equal(expected, ChordExtensionInfo.Parse(symbol));

    [Fact]
    public void Presets_are_valid_and_distinct()
    {
        var symbols = ChordPresets.Common.Select(p => p.Symbol).ToList();
        Assert.Equal(symbols.Distinct(), symbols);
        Assert.Contains("m7♭5", symbols);
        Assert.Contains("dim7", symbols);
        Assert.Contains("7♯9", symbols);
    }

    [Fact]
    public void Picking_a_preset_sets_type_and_extensions_and_the_picker_follows_the_chord()
    {
        var vm = new MainViewModel();
        vm.BuildFrom(4, BuildMode.Chord, ChordQuality.Major);
        vm.SelectedPreset = vm.ChordPresets.First(c => c.Label == "m7♭5");
        Assert.Equal("Em7♭5", vm.Current.Name);
        Assert.Equal(ChordQuality.Diminished, (ChordQuality)vm.SelectedQuality.Value);
        Assert.Equal([ChordExtension.Seventh], vm.Extensions.Where(c => c.IsChecked).Select(c => c.Extension));

        vm.Extensions.First(c => c.Extension == ChordExtension.Ninth).IsChecked = true; // not a preset any more
        Assert.Equal("Em9♭5", vm.Current.Name);
        Assert.Null(vm.SelectedPreset);

        vm.SelectedPreset = vm.ChordPresets.First(c => c.Label == "7");
        Assert.Equal("E7", vm.Current.Name);
        Assert.Same(vm.ChordPresets.First(c => c.Label == "7"), vm.SelectedPreset);
    }

    [Fact]
    public void Power_chord_type_clears_the_extensions()
    {
        var vm = new MainViewModel();
        vm.BuildFrom(4, BuildMode.Chord, ChordQuality.Major);
        vm.Extensions.First(c => c.Extension == ChordExtension.Seventh).IsChecked = true;
        vm.SelectedQuality = vm.ChordQualities.First(c => (ChordQuality)c.Value == ChordQuality.Power);
        Assert.Equal("E5", vm.Current.Name);
        Assert.DoesNotContain(vm.Extensions, c => c.IsChecked);
    }

    [Fact]
    public void Scale_picker_shows_one_family_at_a_time()
    {
        var vm = new MainViewModel();
        vm.BuildFrom(9, BuildMode.Scale, ScaleType.MinorPentatonic);
        Assert.Equal(ScaleFamily.PentatonicBlues, (ScaleFamily)vm.SelectedScaleFamily.Value);
        Assert.Contains(vm.SelectedScale, vm.ScaleTypesInFamily);

        // picking a family shows its first scale
        vm.SelectedScaleFamily = vm.ScaleFamilies.First(c => (ScaleFamily)c.Value == ScaleFamily.HarmonicMinorModes);
        Assert.Equal("A harmonic minor", vm.Current.Name);
        Assert.All(vm.ScaleTypesInFamily, c => Assert.Equal(ScaleFamily.HarmonicMinorModes, ((ScaleType)c.Value).Family()));

        // a scale from another family (menu, library) switches the family too
        vm.BuildFrom(9, BuildMode.Scale, ScaleType.WholeTone);
        Assert.Equal(ScaleFamily.Symmetric, (ScaleFamily)vm.SelectedScaleFamily.Value);
        Assert.Equal("A whole tone", vm.Current.Name);
    }
}
