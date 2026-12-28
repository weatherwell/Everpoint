using Everpoint.Core.Model;
using Everpoint.Core.Songwriting;

namespace Everpoint.Tests;

/// <summary>Create: a song written from a style, a mood and sections.</summary>
public class SongBuilderTests
{
    public static TheoryData<string> Styles() => new(SongStyles.All.Select(s => s.Key));

    private static SongStyle Style(string key) => SongStyles.All.Single(s => s.Key == key);

    [Theory]
    [InlineData("i", 0, true)]
    [InlineData("bVI", 8, false)]
    [InlineData("bVII", 10, false)]
    [InlineData("iv", 5, true)]
    [InlineData("bII", 1, false)]
    [InlineData("vii°", 11, true)]
    public void Roman_numerals_count_from_the_major_scale(string text, int semitones, bool minor)
    {
        var chord = ChordStep.Parse(text);
        Assert.Equal(semitones, chord.Semitones);
        Assert.Equal(minor, chord.Minor);
    }

    [Fact]
    public void A_progression_reads_in_its_own_mode()
    {
        Assert.Equal("i – VI – VII – VII", SongStyles.HeavyMetal.Moods[0].VerseLabel(ScaleType.NaturalMinor));
        Assert.Equal("I – ♭VII – IV – I", SongStyles.Rock.Moods[1].VerseLabel(ScaleType.Major));
        Assert.Equal("i – ♭V – i – II", SongStyles.HeavierMetal.Moods[1].VerseLabel(ScaleType.Phrygian));
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void Every_mood_of_every_style_makes_whole_bars_that_can_be_played(string key)
    {
        var style = Style(key);
        foreach (var mood in style.Moods)
        {
            var plan = new SongPlan(style, mood, style.DefaultSections());
            var song = SongBuilder.Build(plan);
            var bars = plan.Sections.Sum(s => s.Bars);
            Assert.Equal(bars, song.Phrase.Bars!.Count);
            Assert.Equal(bars, song.Phrase.Steps.Sum(s => s.Duration.Value), 6);
            var board = new Fretboard(song.Tuning, 24);
            foreach (var note in song.Phrase.Steps.SelectMany(s => s.Notes))
            {
                Assert.InRange(note.Fret, 0, 15);
                Assert.Equal(board.GetMidiAt(note.StringIndex, note.Fret), note.Midi);
            }
            Assert.All(song.Phrase.Steps, s => Assert.True(s.Notes.Select(n => n.StringIndex).Distinct().Count() == s.Notes.Count));
        }
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void The_song_ends_on_the_tonic_held_for_a_whole_bar(string key)
    {
        var style = Style(key);
        var last = SongBuilder.Build(SongPlan.Default(style)).Phrase.Steps[^1];
        Assert.Equal(1.0, last.Duration.Value, 6);
        Assert.Equal(NoteNames.Mod12(style.TonicMidi), last.Notes.MinBy(n => n.Midi)!.PitchClass);
        Assert.All(last.Notes, n => Assert.Equal(style.OpenChords, n.Style?.LetRing ?? false));
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void Only_open_chords_ring_on_power_chords_sound_their_own_length(string key)
    {
        var style = Style(key);
        var song = SongBuilder.Build(SongPlan.Default(style));
        var ringing = song.Phrase.Steps.SelectMany(s => s.Notes).Any(n => n.Style?.LetRing == true);
        Assert.Equal(style.OpenChords, ringing);
    }

    [Fact]
    public void Sections_are_named_on_their_first_bar()
    {
        var song = SongBuilder.Build(SongPlan.Default(SongStyles.HeavyMetal));
        var named = song.Phrase.Bars!.Select((b, i) => (b.Section, i)).Where(x => x.Section is not null).ToList();
        Assert.Equal([("Intro", 0), ("Verse", 4), ("Chorus", 12), ("Verse", 20), ("Chorus", 28), ("Outro", 36)], named);
    }

    [Fact]
    public void The_same_seed_writes_the_same_song_and_another_seed_other_riffs()
    {
        var plan = SongPlan.Default(SongStyles.HeavyMetal) with { Sections = [new(SongSectionKind.Verse, 4, Texture.Riff), new(SongSectionKind.Outro, 1, Texture.Ring)] };
        string Tab(int seed) => string.Join(" ", SongBuilder.Build(plan with { Seed = seed }).Phrase.Steps.Select(s => $"{s.Duration}:{string.Join(",", s.Notes.Select(n => $"{n.StringIndex}/{n.Fret}"))}"));
        Assert.Equal(Tab(1), Tab(1));
        Assert.Contains(Enumerable.Range(2, 10), seed => Tab(seed) != Tab(1));
    }

    [Fact]
    public void The_metal_pedal_chugs_on_the_open_low_string_palm_muted()
    {
        var plan = SongPlan.Default(SongStyles.HeavierMetal) with { Sections = [new(SongSectionKind.Verse, 2, Texture.Pedal), new(SongSectionKind.Outro, 1, Texture.Ring)] };
        var steps = SongBuilder.Build(plan).Phrase.Steps;
        var chugs = steps.Where(s => s.Notes is [{ Style.PalmMute: true }]).ToList();
        Assert.NotEmpty(chugs);
        Assert.All(chugs.Take(3), s => Assert.Equal((0, 0), (s.Notes[0].StringIndex, s.Notes[0].Fret)));
    }

    [Theory]
    [InlineData("I", "3 2 0 0 0 3")]   // G
    [InlineData("IV", "x 3 2 0 1 0")]  // C
    [InlineData("V", "x x 0 2 3 2")]   // D
    [InlineData("vi", "0 2 2 0 0 0")]  // Em
    [InlineData("ii", "x 0 2 2 1 0")]  // Am
    public void Acoustic_chords_take_their_open_shapes(string numeral, string shape)
    {
        var song = SongBuilder.Build(new SongPlan(SongStyles.Acoustic, new SongMood("Hopeful", numeral, numeral),
            [new(SongSectionKind.Chorus, 1, Texture.Strum), new(SongSectionKind.Outro, 1, Texture.Ring)]));
        var chord = song.Phrase.Steps[0].Notes;
        var frets = Enumerable.Range(0, 6).Select(s => chord.FirstOrDefault(n => n.StringIndex == s)?.Fret.ToString() ?? "x");
        Assert.Equal(shape, string.Join(" ", frets));
    }

    [Fact]
    public void Every_pattern_fills_a_bar_with_note_values_a_tab_can_write()
    {
        int[] writable = [1, 2, 3, 4, 6, 8, 12, 16]; // sixteenths: plain and dotted values
        foreach (var pattern in BarWriter.AllPatterns)
        {
            Assert.Equal(16, pattern.Length);
            Assert.NotEqual('-', pattern[0]);
            foreach (var run in System.Text.RegularExpressions.Regex.Matches(pattern, "[^-]-*").Select(m => m.Length))
                Assert.Contains(run, writable);
        }
    }

    [Fact]
    public void The_banks_are_big_enough_that_the_same_plan_rarely_comes_out_the_same()
    {
        var plan = SongPlan.Default(SongStyles.HeavyMetal);
        var songs = Enumerable.Range(0, 20).Select(seed => string.Join(" ", SongBuilder.Build(plan with { Seed = seed }).Phrase.Steps
            .Select(s => $"{s.Duration}:{string.Join(",", s.Notes.Select(n => $"{n.StringIndex}/{n.Fret}"))}"))).Distinct().Count();
        Assert.True(songs >= 18, $"{songs} different songs out of 20");
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void The_band_plays_drums_a_bass_on_the_roots_and_a_sung_melody(string key)
    {
        var style = Style(key);
        var plan = SongPlan.Default(style);
        var song = SongBuilder.Build(plan);
        Assert.Equal([Everpoint.Core.Import.BackingKind.Drums, Everpoint.Core.Import.BackingKind.Bass, Everpoint.Core.Import.BackingKind.Melody],
            song.Band.Select(t => t.Kind));
        var bars = song.Phrase.Bars!.Count;
        Assert.All(song.Band, t => Assert.All(t.Hits, h => Assert.InRange(h.StartWhole, 0, bars)));
        Assert.Contains(song.Band[0].Hits, h => h.Midi == 38); // a snare
        Assert.Contains(song.Band[0].Hits, h => h.Midi == 49); // a crash opens sections

        var tonic = NoteNames.Mod12(style.TonicMidi);
        var verse = ChordStep.ParseAll(plan.Mood.Verse);
        var firstVerseBar = 8; // the second half of the first verse (bars 4–11): the bass comes in there
        var bass = song.Band[1].Hits.Where(h => h.StartWhole >= firstVerseBar && h.StartWhole < firstVerseBar + 1).ToList();
        Assert.Equal(NoteNames.Mod12(tonic + verse[0].Semitones), NoteNames.Mod12(bass[0].Midi));
        Assert.All(song.Band[1].Hits, h => Assert.InRange(h.Midi, 28, 47));

        var scale = style.Mode.Formula();
        var melody = song.Band[2].Hits;
        Assert.NotEmpty(melody);
        // the style's own scale; a note moved off a clash lands on the chord, which may lie outside it (bVII in major)
        Assert.All(melody, h => Assert.True(scale.Contains(NoteNames.Mod12(h.Midi - tonic)) ||
            ChordAt(h.StartWhole).Contains(NoteNames.Mod12(h.Midi)), $"{h.Midi} at {h.StartWhole}"));
        // sung in phrases of two bars: a handful of notes, three or four pitches, room to breathe
        foreach (var phrase in melody.GroupBy(h => (int)h.StartWhole / 2))
        {
            Assert.InRange(phrase.Count(), 4, 8);
            Assert.InRange(phrase.Select(h => h.Midi).Distinct().Count(), 2, 5);
            Assert.True(phrase.Sum(h => h.LengthWhole) < 1.85, "a phrase leaves a breath");
        }
        IReadOnlyList<int> ChordAt(double whole)
        {
            var b = (int)whole;
            var steps = b < 4 || b >= 12 && b < 20 || b >= 28 && b < 36 ? ChordStep.ParseAll(plan.Mood.Chorus) : verse;
            return (b < 4 ? verse : steps)[b % 4 % (b < 4 ? verse.Count : steps.Count)].PitchClasses(tonic);
        }
        Assert.DoesNotContain(melody, h => h.StartWhole < 4 || h.StartWhole >= bars - 2); // no singing in the intro or the outro
    }

    [Fact]
    public void The_chorus_hook_comes_back_the_same_each_time()
    {
        var song = SongBuilder.Build(SongPlan.Default(SongStyles.Rock) with { Seed = 5 });
        string Hook(double from) => string.Join(" ", song.Band[2].Hits.Where(h => h.StartWhole >= from && h.StartWhole < from + 1).Select(h => $"{h.StartWhole - from}:{h.Midi}"));
        Assert.Equal(Hook(12), Hook(16)); // the chorus starts at bar 12 (intro 4, verse 8): with its chords, every four bars
        Assert.Equal(Hook(12), Hook(28)); // and so does the second chorus
    }

    [Fact]
    public void A_pre_chorus_climbs_into_the_chorus_and_a_breakdown_strips_the_band_down()
    {
        var plan = SongPlan.Default(SongStyles.Pop) with
        {
            Sections =
            [
                new(SongSectionKind.Verse, 4, Texture.Picking), new(SongSectionKind.PreChorus, 4, Texture.Strum),
                new(SongSectionKind.Chorus, 4, Texture.Strum), new(SongSectionKind.Breakdown, 4, Texture.Picking),
                new(SongSectionKind.Chorus, 4, Texture.Strum), new(SongSectionKind.Outro, 1, Texture.Ring),
            ],
        };
        var song = SongBuilder.Build(plan);
        Assert.Equal(["Verse", "Pre-chorus", "Chorus", "Breakdown", "Chorus", "Outro"],
            song.Phrase.Bars!.Select(b => b.Section).OfType<string>());

        // the pre-chorus goes IV to V: in G, C then D
        var bass = song.Band[1].Hits;
        Assert.Equal(0, NoteNames.Mod12(bass.First(h => h.StartWhole >= 4).Midi));     // C
        Assert.Equal(2, NoteNames.Mod12(bass.First(h => h.StartWhole >= 6).Midi));     // D

        // the breakdown (bars 12–15): no drums but the snare building in its last bar, no singing
        var drums = song.Band[0].Hits.Where(h => h.StartWhole >= 12 && h.StartWhole < 16).ToList();
        Assert.All(drums, h => { Assert.Equal(38, h.Midi); Assert.True(h.StartWhole >= 15); });
        Assert.NotEmpty(drums);
        Assert.DoesNotContain(song.Band[2].Hits, h => h.StartWhole >= 12 && h.StartWhole < 16);

        // the first pop chorus opens on held chords (one step a bar), the second plays straight away
        var starts = song.Phrase.StepStarts();
        int Steps(int bar) => starts.Count(t => t >= bar - 1e-9 && t < bar + 1 - 1e-9);
        Assert.Equal(1, Steps(8));
        Assert.True(Steps(16) > 1);
    }
}

/// <summary>The Create page: it covers the work area like Technique, and Build opens the song in the editor.</summary>
public class CreatePageTests
{
    private static Everpoint.App.ViewModels.MainViewModel OnCreate()
    {
        var vm = new Everpoint.App.ViewModels.MainViewModel();
        vm.SelectedFeaturedMode = vm.Sections[0];
        return vm;
    }

    private static void Next(Everpoint.App.ViewModels.MainViewModel vm, int times = 1)
    {
        for (var i = 0; i < times; i++) vm.CreateNextCommand.Execute(null);
    }

    [Fact]
    public void Create_covers_the_editor_and_Build_opens_the_song_in_Play_in_its_tuning()
    {
        var vm = OnCreate();
        Assert.True(vm.IsCreate);
        Assert.True(vm.IsCovered);
        Assert.False(vm.IsTechnique);
        Assert.False(vm.ShowsNeck);
        Assert.Equal("/create", vm.Route);
        // every part balanced: intro, verse, chorus, verse, chorus, bridge, chorus, outro
        Assert.Equal(8, vm.CreateSections.Count);

        vm.SelectedCreateStyle = vm.CreateStyles.Single(c => c.Value == SongStyles.HeavierMetal);
        vm.BuildSongCommand.Execute(null);

        Assert.False(vm.IsCreate);
        Assert.False(vm.IsCovered);
        Assert.True(vm.IsPlayView);
        Assert.Equal(SongStyles.HeavierMetal.Tuning.OpenStringsMidi, vm.Board.Tuning.OpenStringsMidi);
        Assert.Equal(8 * 6 + 4 + 4, vm.Phrase.Bars!.Count); // the bridge short
    }

    [Fact]
    public void Every_part_is_short_balanced_or_long_and_some_can_be_left_out()
    {
        var vm = OnCreate();
        vm.SelectedCreateGenre = vm.CreateGenres.Single(g => (string)g.Value == "Rock");
        Next(vm, 3);
        Assert.Equal(SongSectionKind.Intro, vm.CreatePart!.Kind);
        Assert.Equal(["None", "Short", "Balanced", "Long"], vm.CreatePart.Lengths.Select(l => l.Label));
        Assert.Equal("Balanced", vm.CreatePart.SelectedLength!.Label);
        vm.CreatePart.SelectedLength = vm.CreatePart.Lengths[0];
        Assert.False(vm.CreatePart.HasBars);
        Next(vm);
        Assert.Equal(SongSectionKind.Verse, vm.CreatePart!.Kind);
        Assert.Equal(["Short", "Balanced", "Long"], vm.CreatePart.Lengths.Select(l => l.Label)); // a song needs its verse
        vm.CreatePart.SelectedLength = vm.CreatePart.Lengths[0];
        vm.CreatePart.MoreCommand.Execute(null); // advanced: one bar more, none of the three
        Assert.Equal(5, vm.CreatePart.Bars);
        Assert.Null(vm.CreatePart.SelectedLength);
        Next(vm, 2);
        vm.CreatePart!.SelectedLength = vm.CreatePart.Lengths[0]; // no bridge
        Next(vm, 3);
        Assert.True(vm.IsArrangementStep);
        Assert.Equal([SongSectionKind.Verse, SongSectionKind.Chorus, SongSectionKind.Verse, SongSectionKind.Chorus, SongSectionKind.Outro],
            vm.CreateSections.Select(s => s.Kind));
        Assert.Equal([5, 8, 5, 8, 4], vm.CreatePlan(1).Sections.Select(s => s.Bars));
    }

    [Fact]
    public void Extra_parts_picked_get_steps_of_their_own_and_a_place_in_the_song()
    {
        var vm = OnCreate();
        vm.SelectedCreateGenre = vm.CreateGenres.Single(g => (string)g.Value == "Rock");
        Next(vm, 8);
        Assert.True(vm.IsExtrasStep);
        vm.CreateExtras.Single(p => p.Kind == SongSectionKind.PreChorus).IsChosen = true;
        vm.CreateExtras.Single(p => p.Kind == SongSectionKind.Interlude).IsChosen = true;
        Next(vm);
        Assert.Equal(SongSectionKind.PreChorus, vm.CreatePart!.Kind);
        Assert.DoesNotContain(vm.CreatePart.Lengths, l => (int)l.Value == 0);
        Next(vm);
        Assert.Equal(SongSectionKind.Interlude, vm.CreatePart!.Kind);
        Next(vm);
        Assert.True(vm.IsArrangementStep);
        Assert.Equal([SongSectionKind.Intro, SongSectionKind.Verse, SongSectionKind.PreChorus, SongSectionKind.Chorus, SongSectionKind.Interlude,
            SongSectionKind.Verse, SongSectionKind.PreChorus, SongSectionKind.Chorus, SongSectionKind.Bridge, SongSectionKind.Chorus, SongSectionKind.Outro],
            vm.CreateSections.Select(s => s.Kind));
        Assert.Contains(vm.CreateSectionKinds, c => (SongSectionKind)c.Value == SongSectionKind.Interlude);
        var song = SongBuilder.Build(vm.CreatePlan(3));
        Assert.Contains(song.Phrase.Bars!, b => b.Section == "Interlude");
    }

    [Fact]
    public void Sections_can_be_added_before_the_outro_and_taken_out()
    {
        var vm = OnCreate();
        vm.AddCreateSectionCommand.Execute(vm.CreateSectionKinds.Single(c => (SongSectionKind)c.Value == SongSectionKind.Bridge));
        Assert.Equal(SongSectionKind.Bridge, vm.CreateSections[^2].Kind);
        vm.CreateSections[0].RemoveCommand.Execute(null);
        Assert.Equal(SongSectionKind.Verse, vm.CreateSections[0].Kind);
        Assert.True(vm.Navigate("/create"));
    }

    [Fact]
    public void The_steps_go_one_by_one_on_a_quiet_bar_and_metal_asks_its_kind_but_rock_does_not()
    {
        var vm = OnCreate();
        Assert.True(vm.IsGenreStep);
        Assert.Equal(0, vm.CreateProgress);
        Assert.False(vm.CanGoBackInCreate);
        Next(vm);
        Assert.True(vm.IsStyleStep); // metal: heavy or heavier
        vm.CreateBackCommand.Execute(null);
        vm.SelectedCreateGenre = vm.CreateGenres.Single(g => (string)g.Value == "Rock");
        Next(vm);
        Assert.True(vm.IsMoodStep); // rock has one kind: no question about it
        Next(vm);
        Assert.True(vm.IsTempoStep);
        Next(vm, 7);
        Assert.True(vm.IsArrangementStep);
        Next(vm);
        Assert.True(vm.IsFinishStep);
        Assert.Equal(100, vm.CreateProgress);
        Assert.Contains("56", vm.CreateSummaryFacts);
    }

    [Fact]
    public void Advanced_borrows_the_chords_of_verse_and_chorus_from_the_style_s_other_moods()
    {
        var vm = OnCreate();
        Assert.False(vm.IsCreateAdvanced);
        var mood = SongStyles.HeavyMetal.Moods[0];
        Assert.Equal(mood.Verse, (string)vm.CreateVerseProgressions[0].Value); // the mood's own first
        vm.SelectedCreateVerse = vm.CreateVerseProgressions[2];
        Assert.Equal(SongStyles.HeavyMetal.Moods[2].Verse, vm.CreatePlan(1).Mood.Verse);
        Assert.Equal(mood.Chorus, vm.CreatePlan(1).Mood.Chorus);
        vm.SelectedCreateMood = vm.CreateMoods[1]; // another mood brings its own back
        Assert.Equal(SongStyles.HeavyMetal.Moods[1].Verse, vm.CreatePlan(1).Mood.Verse);
    }

    [Fact]
    public void A_song_comes_in_a_key_by_chance_and_one_can_be_chosen()
    {
        var vm = OnCreate();
        Assert.Contains((int)vm.SelectedCreateKey!.Value, SongStyles.HeavyMetal.Keys);
        vm.SelectedCreateKey = vm.CreateKeys.Single(k => k.Label == "Am");
        var song = SongBuilder.Build(vm.CreatePlan(5));
        var last = song.Phrase.Steps[^1];
        Assert.Equal(9, last.Notes.MinBy(n => n.Midi)!.PitchClass); // home on A
        Assert.EndsWith("Am", vm.CreateSummary);
    }

    [Fact]
    public void A_written_song_can_be_changed_in_Play_and_is_written_again_with_the_same_riffs()
    {
        var vm = OnCreate();
        vm.BuildSongCommand.Execute(null);
        Assert.True(vm.ShowsSongTweaks);
        var bars = vm.Phrase.Bars!.Count;
        var verse = vm.CreateSongParts.Single(p => p.Kind == SongSectionKind.Verse);
        verse.LessCommand.Execute(null);
        // written again once the change rests a moment
        var waited = DateTime.UtcNow;
        while (vm.Phrase.Bars!.Count == bars && DateTime.UtcNow - waited < TimeSpan.FromSeconds(3)) Thread.Sleep(20);
        Assert.Equal(bars - 2, vm.Phrase.Bars!.Count); // two verses, a bar shorter each
        Assert.True(vm.IsPlayView);
    }

    [Fact]
    public void Sections_vary_inside_by_a_form_not_one_pattern_over_and_over()
    {
        var plan = SongPlan.Default(SongStyles.Rock) with { Sections = [new SectionPlan(SongSectionKind.Verse, 8, Texture.ChuggedChords)] };
        var distinct = Enumerable.Range(0, 20).Select(seed =>
        {
            var phrase = SongBuilder.Build(plan with { Seed = seed }).Phrase;
            var starts = phrase.StepStarts();
            return Enumerable.Range(0, 7).Select(b => string.Join(",", phrase.Steps.Where((_, i) => starts[i] >= b * phrase.BarLength - 1e-9 && starts[i] < (b + 1) * phrase.BarLength - 1e-9)
                .Select(st => $"{st.Duration}{st.Notes.Count}{st.Notes.Any(n => n.Style?.PalmMute == true)}"))).Distinct().Count();
        }).ToList();
        Assert.Contains(distinct, d => d >= 3); // some sections have three or more different bars
    }

    [Fact]
    public void Sections_move_between_the_intro_and_the_outro_only()
    {
        var vm = OnCreate(); // intro, verse, chorus, verse, chorus, bridge, chorus, outro
        Assert.False(vm.MoveCreateSection(0, 2)); // the intro stays
        Assert.False(vm.MoveCreateSection(7, 1)); // so does the outro
        Assert.True(vm.MoveCreateSection(2, 1));  // the chorus first
        Assert.Equal([SongSectionKind.Intro, SongSectionKind.Chorus, SongSectionKind.Verse], vm.CreateSections.Take(3).Select(s => s.Kind));
        Assert.True(vm.MoveCreateSection(1, 9));  // as far as it can go: just before the outro
        Assert.Equal(SongSectionKind.Chorus, vm.CreateSections[6].Kind);
        Assert.Equal(SongSectionKind.Outro, vm.CreateSections[7].Kind);
    }

    [Fact]
    public void The_tempo_feel_changes_the_tempo_and_never_the_notes()
    {
        var style = SongStyles.HeavyMetal;
        var plan = SongPlan.Default(style);
        var balanced = SongBuilder.Build(plan).Phrase;
        var slow = SongBuilder.Build(plan with { Feel = TempoFeel.Slow }).Phrase;
        var fast = SongBuilder.Build(plan with { Feel = TempoFeel.Fast }).Phrase;
        Assert.Equal((105, 140, 170), (slow.Tempo, balanced.Tempo, fast.Tempo));
        Assert.Equal(balanced.Steps.Select(s => s.Duration), slow.Steps.Select(s => s.Duration));
        Assert.Equal(balanced.Steps.Select(s => s.Duration), fast.Steps.Select(s => s.Duration));
    }

    [Fact]
    public void A_written_song_brings_its_band_into_the_mix_and_another_phrase_lets_it_go()
    {
        var vm = new Everpoint.App.ViewModels.MainViewModel();
        vm.SelectedFeaturedMode = vm.Sections[0];
        vm.BuildSongCommand.Execute(null);
        Assert.True(vm.ShowsBand);
        Assert.Equal(4, vm.MixTracks.Count); // guitar, drums, bass, melody
        vm.SelectedFeaturedMode = vm.EditorModes[0]; // the song opened in Play; it is cleared in the editor
        vm.ClearPhraseCommand.Execute(null);
        Assert.False(vm.ShowsBand);
    }
}
