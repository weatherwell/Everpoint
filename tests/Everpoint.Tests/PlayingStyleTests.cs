using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

public class PlayingStyleTests
{
    private const int Rate = WaveRenderer.SampleRate;

    private static short[] Render(params (int stringIndex, int holdMs, int advanceMs, NoteStyle? style)[] notes)
    {
        var r = new WaveRenderer(5, new SteelAcoustic());
        foreach (var (s, hold, advance, style) in notes)
            r.PlayNotes([new PlayedNote(220, s, hold, style)], advance);
        return r.ToSamples();
    }

    private static double Loudness(short[] s, double fromSec, double toSec)
    {
        var a = (int)(fromSec * Rate);
        var b = Math.Min(s.Length, (int)(toSec * Rate));
        return a >= b ? 0 : s.Skip(a).Take(b - a).Average(x => Math.Abs((double)x));
    }

    [Fact]
    public void A_note_without_a_style_stops_after_its_length_like_a_plain_note()
    {
        var unstyled = Render((0, 200, 1000, null));
        var ringing = Render((0, 200, 1000, new NoteStyle(LetRing: true)));
        Assert.True(Loudness(unstyled, 0.3, 0.6) < 1);
        Assert.True(Loudness(ringing, 0.3, 0.6) > 50);
    }

    [Fact]
    public void A_note_that_does_not_let_ring_stops_after_its_length()
    {
        var held = Render((0, 200, 1000, new NoteStyle()));
        var ringing = Render((0, 200, 1000, new NoteStyle(LetRing: true)));
        Assert.True(Loudness(held, 0.3, 0.6) < 1);
        Assert.True(Loudness(ringing, 0.3, 0.6) > 100);
    }

    [Fact]
    public void Playing_a_string_again_silences_its_previous_note()
    {
        // two notes on the same string vs on two strings: the first one keeps ringing only in the second case
        var same = Render((0, 2000, 300, new NoteStyle(LetRing: true)), (0, 50, 1000, new NoteStyle()));
        var other = Render((0, 2000, 300, new NoteStyle(LetRing: true)), (1, 50, 1000, new NoteStyle()));
        Assert.True(Loudness(same, 0.5, 0.9) < Loudness(other, 0.5, 0.9) / 10);
    }

    [Fact]
    public void Staccato_is_shorter()
    {
        var normal = Render((0, 400, 1000, new NoteStyle()));
        var staccato = Render((0, 400, 1000, new NoteStyle(Staccato: true)));
        Assert.True(Loudness(staccato, 0.25, 0.38) < Loudness(normal, 0.25, 0.38) / 10);
    }

    [Fact]
    public void Palm_mute_dies_away_faster_and_dead_note_is_a_click()
    {
        var open = Render((0, 2000, 2000, new NoteStyle(LetRing: true)));
        var muted = Render((0, 2000, 2000, new NoteStyle(LetRing: true, PalmMute: true)));
        Assert.True(Loudness(muted, 0.4, 0.8) < Loudness(open, 0.4, 0.8) / 3);

        var dead = Render((0, 500, 500, new NoteStyle(Dead: true)));
        Assert.True(Loudness(dead, 0, 0.04) > 50);
        Assert.True(Loudness(dead, 0.06, 0.4) < 1);
    }

    [Fact]
    public void Accent_is_louder_and_ghost_note_quieter()
    {
        var plain = Loudness(Render((0, 300, 300, new NoteStyle(LetRing: true))), 0, 0.3);
        Assert.True(Loudness(Render((0, 300, 300, new NoteStyle(LetRing: true, Accent: 1))), 0, 0.3) > plain * 1.2);
        Assert.True(Loudness(Render((0, 300, 300, new NoteStyle(LetRing: true, Accent: -1))), 0, 0.3) < plain * 0.7);
    }

    [Fact]
    public void Tied_steps_keep_a_held_note_sounding()
    {
        var board = new Fretboard(fretCount: 24);
        var note = new VoicingNote(0, 5, board.GetMidiAt(0, 5), new NoteStyle()); // no let ring
        var phrase = new Phrase([new PhraseStep(NoteDuration.Quarter, [note]), new PhraseStep(NoteDuration.Quarter, [note], Tied: true)], tempo: 60);
        var r = new WaveRenderer(1);
        phrase.Play(r);
        var s = r.ToSamples();
        Assert.True(Loudness(s, 1.4, 1.8) > 20);  // still sounding in the tied second beat
        Assert.True(Loudness(s, 2.2, 2.6) < 1);   // and stops after it
    }

    private const string Styles = """
        <GPIF>
          <Score><Title>Styles</Title></Score>
          <Tracks><Track id="0"><Name>Gtr</Name><InstrumentSet><Type>electricGuitar</Type></InstrumentSet></Track></Tracks>
          <MasterBars><MasterBar><Time>4/4</Time><Bars>0</Bars></MasterBar></MasterBars>
          <Bars><Bar id="0"><Voices>0</Voices></Bar></Bars>
          <Voices><Voice id="0"><Beats>0 1 2 3</Beats></Voice></Voices>
          <Beats>
            <Beat id="0"><Rhythm ref="0" /><Notes>0</Notes></Beat>
            <Beat id="1"><Rhythm ref="0" /><Notes>1</Notes></Beat>
            <Beat id="2"><Rhythm ref="0" /><Notes>2</Notes></Beat>
            <Beat id="3"><Rhythm ref="0" /><Notes>3</Notes></Beat>
          </Beats>
          <Notes>
            <Note id="0"><Accent>9</Accent><Properties><Property name="String"><String>2</String></Property><Property name="Fret"><Fret>5</Fret></Property><Property name="Midi"><Number>55</Number></Property><Property name="Slide"><Flags>2</Flags></Property></Properties><LetRing /></Note>
            <Note id="1"><Properties><Property name="String"><String>2</String></Property><Property name="Fret"><Fret>7</Fret></Property><Property name="Midi"><Number>57</Number></Property><Property name="HopoOrigin"><Enable /></Property></Properties></Note>
            <Note id="2"><AntiAccent>Normal</AntiAccent><Properties><Property name="String"><String>2</String></Property><Property name="Fret"><Fret>9</Fret></Property><Property name="Midi"><Number>59</Number></Property><Property name="HopoDestination"><Enable /></Property></Properties></Note>
            <Note id="3"><Properties><Property name="String"><String>5</String></Property><Property name="Fret"><Fret>7</Fret></Property><Property name="Midi"><Number>71</Number></Property>
              <Property name="Harmonic"><Enable /></Property><Property name="HarmonicType"><HType>natural</HType></Property><Property name="HarmonicFret"><HFret>7</HFret></Property></Properties></Note>
          </Notes>
          <Rhythms><Rhythm id="0"><NoteValue>Quarter</NoteValue></Rhythm></Rhythms>
        </GPIF>
        """;

    [Fact]
    public void Guitar_pro_playing_styles_are_read()
    {
        var steps = GuitarProFile.FromXml(Styles).ToPhrase(0).Steps;
        var first = steps[0].Notes[0].Style!;
        Assert.True(first.LetRing);
        Assert.True(first.Staccato);                    // Accent flag 1
        Assert.Equal(1, first.Accent);                  // Accent flag 8

        var slidTo = steps[1].Notes[0].Style!;
        Assert.Equal(-2, slidTo.SlideFrom);             // legato slide from G (55) up to A (57)
        Assert.True(slidTo.Legato);

        var pulled = steps[2].Notes[0].Style!;
        Assert.True(pulled.Legato);                     // hammer-on destination
        Assert.Equal(-1, pulled.Accent);                // ghost note

        Assert.Equal(12, steps[3].Notes[0].Style!.HarmonicShift); // natural harmonic at the 7th fret: an octave above the fretted B
        Assert.Equal(HarmonicKind.Natural, steps[3].Notes[0].Style!.Harmonic);
        Assert.Contains("N.H.", steps[3].Marks);
        Assert.Contains("sl", steps[1].Marks);
    }
}
