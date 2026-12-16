using System.IO.Compression;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Import;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

/// <summary>
/// The importer against a small hand-written score.gpif (our own notes, same structure as Guitar Pro 7/8 writes).
/// Bar 1 (4/4, "Intro"): ♪ E chord-ish (2 notes), ♪. A with vibrato (open string: left out) + palm mute, ♬ rest, ♩ D bent a full tone, ♩ D tied, a grace note (skipped)
/// Bar 2 (3/4): triplet ♪ ×3 then ♩.. (double-dotted quarter) — 3/4 = 1/4 + 7/16 + … the rest is padded
/// Bar 3 (6/8): empty → a padding rest
/// </summary>
public class GuitarProTests
{
    internal const string Gpif = """
        <GPIF>
          <Score><Title> Practice Riff </Title><Artist> Everpoint </Artist></Score>
          <MasterTrack><Automations><Automation><Type>Tempo</Type><Bar>0</Bar><Value>96 2</Value></Automation><Automation><Type>Tempo</Type><Bar>1</Bar><Value>120 1</Value></Automation><Automation><Type>Tempo</Type><Bar>2</Bar><Value>144 2</Value></Automation></Automations></MasterTrack>
          <Tracks>
            <Track id="0"><Name> Guitar </Name><InstrumentSet><Type>electricGuitar</Type></InstrumentSet>
              <Staves><Staff><Properties><Property name="Tuning"><Pitches>40 45 50 55 59 64</Pitches></Property></Properties></Staff></Staves></Track>
            <Track id="1"><Name>Bass</Name><InstrumentSet><Type>electricBass</Type></InstrumentSet>
              <Staves><Staff><Properties><Property name="Tuning"><Pitches>28 33 38 43</Pitches></Property></Properties></Staff></Staves></Track>
          </Tracks>
          <MasterBars>
            <MasterBar><Time>4/4</Time><Bars>0 1</Bars><Section><Text>Intro</Text></Section></MasterBar>
            <MasterBar><Time>3/4</Time><Bars>2 1</Bars></MasterBar>
            <MasterBar><Time>6/8</Time><Bars>3 1</Bars></MasterBar>
          </MasterBars>
          <Bars>
            <Bar id="0"><Voices>0 -1 -1 -1</Voices></Bar>
            <Bar id="1"><Voices>-1 -1 -1 -1</Voices></Bar>
            <Bar id="2"><Voices>1 -1 -1 -1</Voices></Bar>
            <Bar id="3"><Voices>-1 -1 -1 -1</Voices></Bar>
          </Bars>
          <Voices>
            <Voice id="0"><Beats>0 1 2 3 4 9</Beats></Voice>
            <Voice id="1"><Beats>5 6 7 8</Beats></Voice>
          </Voices>
          <Beats>
            <Beat id="0"><Rhythm ref="0" /><Notes>0 1</Notes></Beat>
            <Beat id="1"><Rhythm ref="1" /><Notes>2</Notes></Beat>
            <Beat id="2"><Rhythm ref="2" /></Beat>
            <Beat id="3"><Rhythm ref="3" /><Notes>3</Notes></Beat>
            <Beat id="4"><Rhythm ref="3" /><Notes>4</Notes></Beat>
            <Beat id="9"><GraceNotes>BeforeBeat</GraceNotes><Rhythm ref="2" /><Notes>2</Notes></Beat>
            <Beat id="5"><Rhythm ref="4" /><Notes>2</Notes></Beat>
            <Beat id="6"><Rhythm ref="4" /><Notes>2</Notes></Beat>
            <Beat id="7"><Rhythm ref="4" /><Notes>2</Notes></Beat>
            <Beat id="8"><Rhythm ref="5" /><Notes>2</Notes></Beat>
          </Beats>
          <Notes>
            <Note id="0"><Properties><Property name="String"><String>0</String></Property><Property name="Fret"><Fret>0</Fret></Property><Property name="Midi"><Number>40</Number></Property></Properties></Note>
            <Note id="1"><Properties><Property name="String"><String>1</String></Property><Property name="Fret"><Fret>2</Fret></Property><Property name="Midi"><Number>47</Number></Property></Properties></Note>
            <Note id="2"><Properties><Property name="String"><String>1</String></Property><Property name="Fret"><Fret>0</Fret></Property><Property name="Midi"><Number>45</Number></Property><Property name="PalmMuted"><Enable /></Property></Properties><Vibrato>Slight</Vibrato></Note>
            <Note id="3"><Properties><Property name="String"><String>3</String></Property><Property name="Fret"><Fret>7</Fret></Property><Property name="Midi"><Number>62</Number></Property>
              <Property name="Bended"><Enable /></Property>
              <Property name="BendOriginOffset"><Float>0</Float></Property><Property name="BendOriginValue"><Float>0</Float></Property>
              <Property name="BendDestinationOffset"><Float>50</Float></Property><Property name="BendDestinationValue"><Float>100</Float></Property></Properties></Note>
            <Note id="4"><Properties><Property name="String"><String>3</String></Property><Property name="Fret"><Fret>7</Fret></Property><Property name="Midi"><Number>62</Number></Property></Properties><Tie origin="false" destination="true" /></Note>
          </Notes>
          <Rhythms>
            <Rhythm id="0"><NoteValue>Eighth</NoteValue></Rhythm>
            <Rhythm id="1"><NoteValue>Eighth</NoteValue><AugmentationDot count="1" /></Rhythm>
            <Rhythm id="2"><NoteValue>16th</NoteValue></Rhythm>
            <Rhythm id="3"><NoteValue>Quarter</NoteValue></Rhythm>
            <Rhythm id="4"><NoteValue>Eighth</NoteValue><PrimaryTuplet num="3" den="2" /></Rhythm>
            <Rhythm id="5"><NoteValue>Quarter</NoteValue><AugmentationDot count="2" /></Rhythm>
          </Rhythms>
        </GPIF>
        """;

    private readonly GuitarProFile _file = GuitarProFile.FromXml(Gpif);

    [Fact]
    public void Reads_song_info_and_tracks()
    {
        Assert.Equal("Practice Riff", _file.Title);
        Assert.Equal("Everpoint", _file.Artist);
        Assert.Equal(96, _file.Tempo);
        Assert.Equal(3, _file.BarCount);
        Assert.True(_file.Tracks[0].IsSixStringGuitar);
        Assert.True(_file.Tracks[0].IsStandardTuning);
        Assert.False(_file.Tracks[1].IsSixStringGuitar); // bass: not on our neck yet
    }

    [Fact]
    public void Rhythm_bars_and_sections_add_up()
    {
        var p = _file.ToPhrase(0);
        Assert.Equal(["4/4", "3/4", "6/8"], p.Bars!.Select(b => b.ToString()));
        Assert.Equal("Intro", p.Bars![0].Section);
        Assert.Equal(1 + 0.75 + 0.75, p.Length, 9);            // every bar filled exactly
        Assert.Equal([0, 1, 1.75, 2.5], p.BarStarts(10));
        Assert.Equal(96, p.Tempo);
        Assert.Equal("Everpoint – Practice Riff — Guitar", p.Name);

        var d = p.Steps.Select(s => s.Duration.ToString()).ToList();
        Assert.Equal(["1/8", "3/16", "1/16", "1/4", "1/4"], d.Take(5));           // grace note skipped
        Assert.Equal(["1/12", "1/12", "1/12", "7/16"], d.Skip(6).Take(4));         // triplets, double dot
    }

    [Fact]
    public void Whole_rest_in_a_shorter_bar_ends_with_the_bar()
    {
        var gpif = Gpif.Replace("<Bar id=\"3\"><Voices>-1", "<Bar id=\"3\"><Voices>2")
            .Replace("<Voice id=\"1\">", "<Voice id=\"2\"><Beats>77</Beats></Voice><Voice id=\"1\">")
            .Replace("<Beat id=\"5\">", "<Beat id=\"77\"><Rhythm ref=\"88\" /></Beat><Beat id=\"5\">")
            .Replace("<Rhythms>", "<Rhythms><Rhythm id=\"88\"><NoteValue>Whole</NoteValue></Rhythm>");
        var p = GuitarProFile.FromXml(gpif).ToPhrase(0);
        Assert.True(p.Steps[^1].IsRest);
        Assert.Equal("3/4", p.Steps[^1].Duration.ToString()); // 6/8, not a whole note: the bars after it stay with the band
        Assert.Equal(2.5, p.Length, 9);
    }

    [Fact]
    public void Notes_techniques_ties_and_marks()
    {
        var p = _file.ToPhrase(0);
        Assert.Equal([(0, 0), (1, 2)], p.Steps[0].Notes.Select(n => (n.StringIndex, n.Fret)));
        Assert.Equal(47, p.Steps[0].Notes[1].Midi);

        var open = p.Steps[1];
        Assert.All(open.Notes, n => Assert.Null(n.Technique));                            // the file has vibrato here, but an open string can't be shaken
        Assert.Equal("PM", open.Marks);
        Assert.True(p.Steps[2].IsRest);

        var bend = p.Steps[3].Notes[0].Technique!;
        Assert.Equal(2.0, bend.MaxBend);                        // 100 in the file = a whole tone
        Assert.Equal(1.0, bend.ShiftAt(0.25 * 0.625, 0.625), 2);     // half way up at a quarter of the note
        Assert.Equal("↑full", bend.Mark);

        Assert.True(p.Steps[4].Tied);                           // tie destination: held, not struck again
    }

    [Fact]
    public void Opens_a_real_gp_archive_and_rejects_other_files()
    {
        var dir = Path.Combine(Path.GetTempPath(), "everpoint-gp-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            var gp = Path.Combine(dir, "riff.gp");
            using (var zip = ZipFile.Open(gp, ZipArchiveMode.Create))
            using (var w = new StreamWriter(zip.CreateEntry("Content/score.gpif").Open()))
                w.Write(Gpif);
            Assert.Equal("Practice Riff", GuitarProFile.Open(gp).Title);

            var notGp = Path.Combine(dir, "notes.txt");
            File.WriteAllText(notGp, "hello");
            Assert.Throws<StorageException>(() => GuitarProFile.Open(notGp));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Imported_phrase_opens_in_phrase_mode_with_its_tempo()
    {
        var vm = new App.ViewModels.MainViewModel();
        vm.ImportPhrase(_file.ToPhrase(0));
        Assert.True(vm.IsPhraseMode);
        Assert.Equal(96, vm.Bpm);
        Assert.Equal(0, vm.SelectedStep);
        Assert.Equal(4, vm.PhraseBarStarts.Count);
        Assert.Single(vm.PhraseSections);
    }

    [Fact]
    public void Tempo_changes_become_a_tempo_map_over_the_bars()
    {
        var phrase = _file.ToPhrase(0);
        Assert.Equal(96, phrase.Tempo);
        Assert.Equal([1.0, 60 / 96.0, 144 / 96.0], phrase.Bars!.Select(b => b.TempoScale));  // "120 1" = 120 eighths = 60 quarters
        Assert.Equal(60, phrase.TempoAt(1.1), 6);
        Assert.Equal(144, phrase.TempoAt(1.8), 6);
    }
}
