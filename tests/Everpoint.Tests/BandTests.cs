using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>The other tracks of a song played along: read from the file, timed like the main part, mixed in.</summary>
public class BandTests
{
    // Guitar (track 0): a quarter E per beat. Drums (track 1): kick + hi-hat together on beat 1, snare on 2 (2nd voice: hi-hat eighths).
    // Bass (track 2): a half A tied into the next half (one long note). Bar 2 repeats bar 1 (|: … :|).
    private const string Gpif = """
        <GPIF>
          <Score><Title>Band</Title></Score>
          <MasterTrack><Automations><Automation><Type>Tempo</Type><Bar>0</Bar><Value>120 2</Value></Automation></Automations></MasterTrack>
          <Tracks>
            <Track id="0"><Name>Guitar</Name><InstrumentSet><Type>electricGuitar</Type></InstrumentSet>
              <Staves><Staff><Properties><Property name="Tuning"><Pitches>40 45 50 55 59 64</Pitches></Property></Properties></Staff></Staves></Track>
            <Track id="1"><Name>Drums</Name><InstrumentSet><Type>drumKit</Type></InstrumentSet></Track>
            <Track id="2"><Name>Bass</Name><InstrumentSet><Type>electricBass</Type></InstrumentSet>
              <Staves><Staff><Properties><Property name="Tuning"><Pitches>28 33 38 43</Pitches></Property></Properties></Staff></Staves></Track>
          </Tracks>
          <MasterBars>
            <MasterBar><Time>2/4</Time><Bars>0 1 2</Bars><Repeat start="true" end="true" count="2" /></MasterBar>
          </MasterBars>
          <Bars>
            <Bar id="0"><Voices>0 -1 -1 -1</Voices></Bar>
            <Bar id="1"><Voices>1 2 -1 -1</Voices></Bar>
            <Bar id="2"><Voices>3 -1 -1 -1</Voices></Bar>
          </Bars>
          <Voices>
            <Voice id="0"><Beats>0 0</Beats></Voice>
            <Voice id="1"><Beats>1 2</Beats></Voice>
            <Voice id="2"><Beats>3 3 3 3</Beats></Voice>
            <Voice id="3"><Beats>4 5</Beats></Voice>
          </Voices>
          <Beats>
            <Beat id="0"><Rhythm ref="0" /><Notes>0</Notes></Beat>
            <Beat id="1"><Rhythm ref="0" /><Notes>1 2</Notes></Beat>
            <Beat id="2"><Rhythm ref="0" /><Notes>3</Notes></Beat>
            <Beat id="3"><Rhythm ref="1" /><Notes>4</Notes></Beat>
            <Beat id="4"><Rhythm ref="0" /><Notes>5</Notes></Beat>
            <Beat id="5"><Rhythm ref="0" /><Notes>6</Notes></Beat>
          </Beats>
          <Notes>
            <Note id="0"><Properties><Property name="String"><String>0</String></Property><Property name="Fret"><Fret>0</Fret></Property><Property name="Midi"><Number>40</Number></Property></Properties></Note>
            <Note id="1"><Properties><Property name="String"><String>0</String></Property><Property name="Midi"><Number>36</Number></Property></Properties></Note>
            <Note id="2"><Properties><Property name="String"><String>0</String></Property><Property name="Midi"><Number>42</Number></Property></Properties></Note>
            <Note id="3"><Properties><Property name="String"><String>0</String></Property><Property name="Midi"><Number>38</Number></Property></Properties></Note>
            <Note id="4"><Properties><Property name="String"><String>0</String></Property><Property name="Midi"><Number>42</Number></Property></Properties></Note>
            <Note id="5"><Properties><Property name="String"><String>1</String></Property><Property name="Midi"><Number>33</Number></Property></Properties></Note>
            <Note id="6"><Properties><Property name="String"><String>1</String></Property><Property name="Midi"><Number>33</Number></Property></Properties><Tie origin="false" destination="true" /></Note>
          </Notes>
          <Rhythms>
            <Rhythm id="0"><NoteValue>Quarter</NoteValue></Rhythm>
            <Rhythm id="1"><NoteValue>Eighth</NoteValue></Rhythm>
          </Rhythms>
        </GPIF>
        """;

    private readonly GuitarProFile _file = GuitarProFile.FromXml(Gpif);

    [Fact]
    public void Other_tracks_become_backing_parts_of_the_right_kind()
    {
        var band = _file.BackingTracks(exceptTrack: 0);
        Assert.Equal([BackingKind.Drums, BackingKind.Bass], band.Select(b => b.Kind));
    }

    [Fact]
    public void Drum_hits_on_the_same_beat_all_sound_and_every_voice_is_read()
    {
        var drums = _file.BackingTracks(0).Single(b => b.Kind == BackingKind.Drums);
        // per time round: kick + hat on 1, snare on 2, four hi-hat eighths (2nd voice); played twice (repeat)
        Assert.Equal(2 * 7, drums.Hits.Count);
        Assert.Equal(3, drums.Hits.Count(h => h.StartWhole == 0)); // kick, hat (voice 1) and hat (voice 2)
    }

    [Fact]
    public void A_tied_note_sounds_once_for_both_lengths()
    {
        var bass = _file.BackingTracks(0).Single(b => b.Kind == BackingKind.Bass);
        Assert.Equal(2, bass.Hits.Count);              // one per time round
        Assert.Equal(0.5, bass.Hits[0].LengthWhole, 6); // quarter + tied quarter
        Assert.Equal(0.5, bass.Hits[1].StartWhole, 6);  // the repeat
    }

    [Fact]
    public void Band_follows_the_tempo_of_the_part_played_and_starts_where_it_starts()
    {
        var bass = _file.BackingTracks(0).Single(b => b.Kind == BackingKind.Bass);
        var main = _file.ToPhrase(0);                     // 120 BPM, two bars of 2/4 = 2 s
        var slow = main.WithTempo(60);                    // half speed: 4 s
        var r = bass.Record(slow, 0, new SteelAcoustic());
        Assert.Equal(4 * WaveRenderer.SampleRate, new WaveStream(r, loop: true).Length); // loops together with the slowed part

        // the second time round alone (as if chosen with A–B): its note is at the very start
        var second = bass.Record(main.Range(2, 3), fromWhole: 0.5, new SteelAcoustic());
        var piece = new float[2048];
        new WaveStream(new WaveRenderer(), loop: false, 0, [(second, 1f)]).Read(piece);
        Assert.Contains(piece, x => Math.Abs(x) > 1e-3);
    }

    [Fact]
    public void Drum_kit_makes_a_sound_for_every_common_drum()
    {
        var kit = new DrumKit();
        foreach (var drum in new[] { 36, 38, 42, 46, 49, 51, 43, 37 })
        {
            var hit = kit.Pluck(Note.FrequencyOfMidi(drum), new Random(1));
            Assert.True(hit.Length > 0);
            Assert.InRange(hit.Max(Math.Abs), 0.02f, 1f);
        }
    }
}

/// <summary>The band sits quietly under the part on the neck, whatever the part is like.</summary>
public class BandBalanceTests
{
    private static readonly Instrument Tone = new SteelAcoustic();

    /// <summary>16 quarters at 120: single notes or chords of several strings.</summary>
    private static Phrase Main(int strings) => new([.. Enumerable.Range(0, 16).Select(_ => new PhraseStep(NoteDuration.Quarter,
        [.. Enumerable.Range(0, strings).Select(s => new VoicingNote(s, 5, 45 + 5 * s))]))], 120);

    private static BackingTrack Part(BackingKind kind, int strings, int accent = 0) => new("part", kind,
        [.. Enumerable.Range(0, 16).SelectMany(i => Enumerable.Range(0, strings).Select(s =>
            new BackingHit(i / 4.0, 0.25, kind == BackingKind.Drums ? 38 : 45 + 5 * s, s, new NoteStyle(Accent: accent))))]);

    private static double Heard(BackingTrack part, Phrase main) =>
        BandBalance.Gain(part, main, Tone) * BandBalance.Loudness(part.Events(main, 0).ToList(), part.InstrumentFor(Tone));

    [Theory]
    [InlineData(BackingKind.Guitar)]
    [InlineData(BackingKind.Bass)]
    [InlineData(BackingKind.Drums)]
    [InlineData(BackingKind.Other)]
    public void Every_part_sits_well_under_the_main_one(BackingKind kind)
    {
        var main = Main(1);
        var level = BandBalance.Loudness(Part(BackingKind.Guitar, 1).Events(main, 0).ToList(), Tone); // the main part's own notes
        Assert.InRange(Heard(Part(kind, 1), main) / level, 0.2, 0.7);
    }

    [Fact]
    public void The_drums_carry_the_groove()
    {
        var main = Main(1);
        var drums = Heard(Part(BackingKind.Drums, 1), main);
        Assert.All([BackingKind.Guitar, BackingKind.Bass, BackingKind.Other], kind => Assert.True(drums > 1.3 * Heard(Part(kind, 1), main)));
    }

    [Fact]
    public void Two_guitars_are_equally_loud_whether_they_strum_or_pick_softly()
    {
        var main = Main(1);
        Assert.InRange(Heard(Part(BackingKind.Guitar, 4), main) / Heard(Part(BackingKind.Guitar, 1, accent: -1), main), 0.85, 1.18);
    }

    [Fact]
    public void Under_louder_chords_the_band_plays_louder() =>
        Assert.True(Heard(Part(BackingKind.Bass, 1), Main(4)) > 1.2 * Heard(Part(BackingKind.Bass, 1), Main(1)));
}
