using Everpoint.App.Services;
using Everpoint.Core.Export;
using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Xunit;

namespace Everpoint.Tests;

public class ExportTests
{
    private static readonly Fretboard Board = new();

    private static Phrase Riff() => new(
    [
        PhraseStep.Rest(NoteDuration.Quarter).Toggle(Board, 0, 3),
        PhraseStep.Rest(NoteDuration.Quarter).Toggle(Board, 0, 5),
        PhraseStep.Rest(NoteDuration.Half).Toggle(Board, 1, 7).Toggle(Board, 2, 7),
        PhraseStep.Rest(NoteDuration.Whole).Toggle(Board, 5, 12),
    ], 120, 4, [new PhraseBar(4, 4), new PhraseBar(6, 8, TempoScale: 0.5)]);

    /// <summary>Note-ons (channel, pitch, tick) read back from a MIDI file, with the number of tracks and the tempos.</summary>
    private static (int Tracks, List<(int Channel, int Midi, long Tick)> Notes, List<int> Micros) Read(byte[] midi)
    {
        Assert.Equal("MThd"u8.ToArray(), midi[..4]);
        var tracks = midi[10] << 8 | midi[11];
        var notes = new List<(int, int, long)>();
        var tempos = new List<int>();
        var at = 14;
        for (var t = 0; t < tracks; t++)
        {
            Assert.Equal("MTrk"u8.ToArray(), midi[at..(at + 4)]);
            var length = midi[at + 4] << 24 | midi[at + 5] << 16 | midi[at + 6] << 8 | midi[at + 7];
            var p = at + 8;
            var end = p + length;
            long tick = 0;
            while (p < end)
            {
                long delta = 0;
                byte b;
                do { b = midi[p++]; delta = delta << 7 | (uint)(b & 0x7F); } while ((b & 0x80) != 0);
                tick += delta;
                var status = midi[p++];
                if (status == 0xFF)
                {
                    var type = midi[p++];
                    var len = midi[p++];
                    if (type == 0x51) tempos.Add(midi[p] << 16 | midi[p + 1] << 8 | midi[p + 2]);
                    p += len;
                }
                else if ((status & 0xF0) == 0xC0) p += 1;
                else
                {
                    if ((status & 0xF0) == 0x90) notes.Add((status & 0x0F, midi[p], tick));
                    p += 2;
                }
            }
            at = end;
        }
        return (tracks, notes, tempos);
    }

    [Fact]
    public void A_phrase_becomes_a_midi_file_with_its_tempo_changes_and_the_band_on_its_own_tracks()
    {
        var drums = new BackingTrack("Drums", BackingKind.Drums, [new BackingHit(0, 0.25, 36, 0)]);
        var bass = new BackingTrack("Bass", BackingKind.Bass, [new BackingHit(0.5, 0.5, 28, 0)]);
        var (tracks, notes, tempos) = Read(MidiExport.FromPhrase(Riff(), "Riff", 29, [drums, bass]));

        Assert.Equal(4, tracks); // conductor, your part, drums, bass
        Assert.Equal([500_000, 1_000_000], tempos); // 120, then half speed in the 6/8 bar
        Assert.Equal([(0, 43, 0L), (0, 45, 480L), (0, 52, 960L), (0, 57, 960L), (0, 76, 1920L)],
            notes.Where(n => n.Channel == 0).OrderBy(n => n.Tick).ThenBy(n => n.Midi));
        Assert.Contains((9, 36, 0L), notes);  // drums on channel 10
        Assert.Contains((1, 28, 960L), notes);
    }

    [Fact]
    public void A_chord_is_written_as_it_is_played()
    {
        var (_, notes, tempos) = Read(MidiExport.FromElement(new Chord(9, ChordQuality.Minor), "Am", 25));
        Assert.Equal([500_000], tempos);
        Assert.True(notes.Count >= 3);
        Assert.Equal(new[] { 0, 4, 9 }, notes.Select(n => n.Midi % 12).Distinct().Order());
    }

    [Fact]
    public void Text_tab_has_the_thin_string_on_top_and_frets_where_notes_are_struck()
    {
        var lines = TextTab.Write(Riff(), ["E", "A", "D", "G", "B", "E"]).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var tab = lines.SkipWhile(l => !l.StartsWith("E|")).Take(6).ToList();
        Assert.Equal(6, tab.Count);
        Assert.Contains("12", tab[0]);         // thin E on top
        Assert.StartsWith("E|-3-5--", tab[5]); // low E at the bottom
        Assert.Equal(tab[0].Length, tab[5].Length);
        Assert.Equal(3, tab[5].Count(c => c == '|'));
    }

    [Fact]
    public async Task Wav_export_renders_the_whole_phrase_and_its_ringing_tail()
    {
        var sound = new SoundService(null);
        var wav = await sound.RenderWavAsync(Riff());
        Assert.Equal("RIFF"u8.ToArray(), wav[..4]);
        var seconds = (wav.Length - 44) / 2.0 / 44_100;
        Assert.True(seconds > Riff().SecondsAt(Riff().Length), $"{seconds:0.00} s");
        Assert.Contains(wav.Skip(44), b => b != 0);
    }
}
