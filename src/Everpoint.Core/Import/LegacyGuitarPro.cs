using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Everpoint.Core.Import;

/// <summary>
/// Guitar Pro 3, 4 and 5 files (.gp3, .gp4, .gp5): a binary format, read here and written out as the same score.gpif
/// XML that Guitar Pro 6–8 use, so everything after that (tracks, the phrase, the band, repeats, tempo) is shared.
/// What a guitarist hears and sees is kept: notes, rests, durations, tuplets, ties, time signatures, repeats and
/// endings, sections, tempo and its changes, tunings, bends, slides, hammer-ons, harmonics, palm mute, let ring,
/// dead and ghost notes, accents, staccato, vibrato. Lyrics, chord diagrams, page layout and the mixer are skipped.
/// </summary>
internal sealed class LegacyGuitarPro
{
    private readonly byte[] _data;
    private int _at;
    private int _version; // 300, 400, 406, 500, 510…

    private LegacyGuitarPro(byte[] data) => _data = data;

    public static bool Matches(ReadOnlySpan<byte> start) =>
        start.Length > 20 && start[0] is > 0 and <= 30 && Encoding.ASCII.GetString(start.Slice(1, start[0])).StartsWith("FICHIER GUITAR PRO", StringComparison.Ordinal);

    /// <summary>The score as Guitar Pro 6–8 XML.</summary>
    public static XElement Read(byte[] data)
    {
        try { return new LegacyGuitarPro(data).ReadSong(); }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("Damaged Guitar Pro 3–5 file", ex);
        }
    }

    // ---- the song ----

    private sealed record Track(string Name, int[] TuningHighToLow, bool Percussion, int Program, int Capo);

    private sealed record Header(int Numerator, int Denominator, bool RepeatStart, int RepeatCount, int Endings, string? Marker);

    private sealed class Note
    {
        public int String;          // 1 = the highest string
        public int Fret;
        public bool Tie, Dead, Ghost, Accent, HeavyAccent, Staccato, PalmMute, LetRing, Vibrato, Hammer;
        public int SlideFlags;      // as Guitar Pro 6–8 write them
        public string? Harmonic;    // Natural, Artificial, Tap, Pinch, Semi
        public double HarmonicFret;
        public List<(double Offset, double Value)>? Bend; // offsets 0…100 % of the note, values 100 = a whole tone
    }

    private sealed class Beat
    {
        public int Value = 4;       // 1 whole, 2 half, 4 quarter…
        public bool Dotted;
        public int Tuplet;          // 0, or 3, 5, 6, 7, 9…
        public bool Empty;
        public readonly List<Note> Notes = [];
        public int? Tempo;
    }

    private XElement ReadSong()
    {
        var version = ByteString(30);
        var number = version.Length >= 5 ? version[^4..] : "";
        _version = number switch
        {
            "3.00" => 300, "4.00" => 400, "4.06" => 406, "4.0L" or "4.0l" => 406, "5.00" => 500, "5.10" => 510,
            _ when version.Contains("v5.", StringComparison.Ordinal) => 510,
            _ when version.Contains("v4.", StringComparison.Ordinal) => 406,
            _ when version.Contains("v3.", StringComparison.Ordinal) => 300,
            _ => throw new InvalidDataException("Unknown Guitar Pro version " + version),
        };

        var title = IntUnusedString();
        IntUnusedString(); // subtitle
        var artist = IntUnusedString();
        IntUnusedString(); // album
        IntUnusedString(); // words
        if (_version >= 500) IntUnusedString(); // music
        IntUnusedString(); // copyright
        IntUnusedString(); // tab by
        IntUnusedString(); // instructions
        var notices = Int();
        if (notices is < 0 or > 1000) throw new InvalidDataException("Damaged Guitar Pro 3–5 file");
        for (var i = 0; i < notices; i++) IntUnusedString();

        if (_version < 500) Byte(); // triplet feel
        if (_version >= 400) // lyrics: a track, then five lines with the bar they start on
        {
            Int();
            for (var i = 0; i < 5; i++) { Int(); Skip(Int()); }
        }
        if (_version >= 510) Skip(19); // master volume, effect, equalizer
        if (_version >= 500)
        {
            Skip(30); // page size, margins, proportion, header and footer flags
            for (var i = 0; i < 10; i++) IntByteString(); // header and footer texts
            IntByteString(); // tempo name
        }
        var tempo = Int();
        if (_version >= 510) Byte(); // hide tempo
        Int(); // key signature
        if (_version >= 400) Byte(); // octave

        var programs = new int[64];
        for (var i = 0; i < 64; i++)
        {
            programs[i] = Int();
            Skip(8); // volume, balance, chorus, reverb, phaser, tremolo, 2 unused
        }
        if (_version >= 500) Skip(19 * 2 + 4); // musical directions (coda, segno…), master reverb

        var barCount = Int();
        var trackCount = Int();
        if (barCount is < 0 or > 10_000 || trackCount is < 1 or > 128) throw new InvalidDataException("Damaged Guitar Pro 3–5 file");

        var headers = new List<Header>();
        for (var i = 0; i < barCount; i++) headers.Add(ReadHeader(i == 0 ? null : headers[^1]));
        _headers.Clear();
        var tracks = new List<Track>();
        for (var i = 0; i < trackCount; i++) tracks.Add(ReadTrack(i, programs));

        // bars: per bar, per track, its voices (one before GP5, two since) of beats
        var bars = new List<List<List<Beat>>[]>();
        for (var b = 0; b < barCount; b++)
        {
            var perTrack = new List<List<Beat>>[trackCount];
            for (var t = 0; t < trackCount; t++)
            {
                perTrack[t] = [];
                if (_version >= 500) Byte();
                for (var v = 0; v < (_version >= 500 ? 2 : 1); v++)
                {
                    var beats = new List<Beat>();
                    var count = Int();
                    if (count is < 0 or > 1000) throw new InvalidDataException("Damaged Guitar Pro 3–5 file");
                    for (var i = 0; i < count; i++) beats.Add(ReadBeat(tracks[t]));
                    perTrack[t].Add(beats);
                }
            }
            bars.Add(perTrack);
        }

        return Gpif.Write(title, artist, tempo, headers, tracks, bars);
    }

    private readonly List<Header> _headers = [];

    private Header ReadHeader(Header? previous)
    {
        var header = ReadHeaderFields(previous);
        _headers.Add(header);
        return header;
    }

    private Header ReadHeaderFields(Header? previous)
    {
        var flags = Byte();
        var numerator = (flags & 0x01) != 0 ? Byte() : previous?.Numerator ?? 4;
        var denominator = (flags & 0x02) != 0 ? Byte() : previous?.Denominator ?? 4;
        var repeatCount = 0;
        if ((flags & 0x08) != 0) repeatCount = Byte() + (_version >= 500 ? 0 : 1);
        var endings = 0;
        string? marker = null;
        if ((flags & 0x10) != 0 && _version < 500)
        {
            // the number of endings so far: this bar takes those numbers that the bars since the repeat began left free
            var taken = 0;
            for (var i = _headers.Count - 1; i >= 0; i--)
            {
                if (_headers[i].RepeatCount > 0 && i != _headers.Count - 1) break;
                taken |= _headers[i].Endings;
                if (_headers[i].RepeatStart) break;
            }
            var mask = Byte();
            for (var i = 0; i < 8; i++)
                if (mask > i && (taken & (1 << i)) == 0) endings |= 1 << i;
        }
        if ((flags & 0x20) != 0) { marker = IntByteString(); Skip(4); }
        if ((flags & 0x40) != 0) Skip(2); // key signature
        if (_version >= 500)
        {
            if ((flags & 0x03) != 0) Skip(4); // beaming
            endings = Byte();
            Skip(2); // triplet feel and one more
        }
        return new Header(numerator, denominator, (flags & 0x04) != 0, repeatCount, endings, marker);
    }

    private Track ReadTrack(int index, int[] programs)
    {
        var flags = Byte();
        var name = ByteString(40);
        var strings = Int();
        var tuning = new int[7];
        for (var i = 0; i < 7; i++) tuning[i] = Int();
        Int(); // port
        var channel = Int() - 1;
        Int(); // effect channel
        Int(); // frets
        var capo = Int();
        Skip(4); // colour
        if (_version >= 500)
        {
            Skip(5); // staff flags, unknowns, bank
            Skip(12); // clef mode, two unknowns
            Skip(10 + 2);
            Skip(16); // RSE instrument, style, sound bank, unknown
            if (_version >= 510)
            {
                Skip(4); // equalizer
                IntByteString(); IntByteString(); // effect and its category
            }
        }
        var program = channel is >= 0 and < 64 ? programs[channel] : 25;
        return new Track(name, tuning.Take(Math.Clamp(strings, 1, 7)).ToArray(), (flags & 0x01) != 0, program, Math.Max(capo, 0));
    }

    private Beat ReadBeat(Track track)
    {
        var beat = new Beat();
        var flags = Byte();
        if ((flags & 0x40) != 0) beat.Empty = (Byte() & 0x02) == 0;
        beat.Value = 1 << Math.Clamp(SByte() + 2, 0, 7);
        beat.Dotted = (flags & 0x01) != 0;
        if ((flags & 0x20) != 0) beat.Tuplet = Int() is var n && n is 3 or 5 or 6 or 7 or (>= 9 and <= 13) ? n : 0;
        if ((flags & 0x02) != 0) SkipChord();
        if ((flags & 0x04) != 0) IntUnusedString(); // text
        var beatEffects = (flags & 0x08) != 0 ? ReadBeatEffects() : default;
        if ((flags & 0x10) != 0) beat.Tempo = ReadMixTable();

        var strings = Byte();
        for (var s = 1; s <= 7; s++)
        {
            if ((strings & (1 << (7 - s))) == 0 || s > track.TuningHighToLow.Length) continue;
            if (ReadNote(s) is { } note) beat.Notes.Add(note);
        }
        foreach (var note in beat.Notes)
        {
            note.Vibrato |= beatEffects.Vibrato;
            if (beatEffects.Harmonic is { } h && note.Harmonic is null) { note.Harmonic = h; note.HarmonicFret = h == "Natural" ? note.Fret : 12; }
        }
        if (_version >= 500)
        {
            var flags2 = Short();
            if ((flags2 & 0x0800) != 0) Byte();
        }
        return beat;
    }

    private (bool Vibrato, string? Harmonic) ReadBeatEffects()
    {
        if (_version < 400)
        {
            var flags = Byte();
            if ((flags & 0x20) != 0) { Byte(); Int(); } // tremolo bar or tapping/slapping/popping
            if ((flags & 0x40) != 0) Skip(2); // stroke
            return ((flags & 0x03) != 0, (flags & 0x04) != 0 ? "Natural" : (flags & 0x08) != 0 ? "Artificial" : null);
        }
        var flags1 = Byte();
        var flags2 = Byte();
        if ((flags1 & 0x20) != 0) Byte(); // tapping, slapping, popping
        if ((flags2 & 0x04) != 0) ReadBend(); // tremolo bar
        if ((flags1 & 0x40) != 0) Skip(2); // stroke
        if ((flags2 & 0x02) != 0) Byte(); // pick stroke
        return ((flags1 & 0x02) != 0, null);
    }

    /// <summary>A mix table change; only its tempo matters here.</summary>
    private int? ReadMixTable()
    {
        Byte(); // instrument
        if (_version >= 500) Skip(16); // RSE instrument, style, sound bank, unknown
        var values = new int[6];
        for (var i = 0; i < 6; i++) values[i] = SByte(); // volume, balance, chorus, reverb, phaser, tremolo
        if (_version >= 500) IntByteString(); // tempo name
        var tempo = Int();
        foreach (var v in values) if (v >= 0) Byte(); // how long each change takes
        if (tempo >= 0)
        {
            Byte();
            if (_version >= 510) Byte(); // hide tempo
        }
        if (_version >= 400) Byte(); // which changes apply to all tracks
        if (_version >= 500) Byte(); // wah
        if (_version >= 510) { IntByteString(); IntByteString(); }
        return tempo > 0 ? tempo : null;
    }

    private Note? ReadNote(int stringNumber)
    {
        var note = new Note { String = stringNumber };
        var flags = Byte();
        note.Ghost = (flags & 0x04) != 0;
        note.Accent = (flags & 0x40) != 0;
        note.HeavyAccent = _version >= 500 && (flags & 0x02) != 0;
        if ((flags & 0x20) != 0)
        {
            var type = Byte();
            note.Tie = type == 2;
            note.Dead = type == 3;
        }
        if ((flags & 0x01) != 0 && _version < 500) Skip(2); // its own duration and tuplet
        if ((flags & 0x10) != 0) SByte(); // dynamics
        if ((flags & 0x20) != 0)
        {
            note.Fret = SByte();
            if (note.Fret < 0) { note.Dead = true; note.Fret = 0; }
        }
        if ((flags & 0x80) != 0) Skip(2); // fingering
        if (_version >= 500)
        {
            if ((flags & 0x01) != 0) Skip(8); // duration percent
            Byte(); // accidentals
        }
        if ((flags & 0x08) != 0) ReadNoteEffects(note);
        return (flags & 0x20) != 0 ? note : null; // Guitar Pro doesn't show a note without a fret
    }

    private void ReadNoteEffects(Note note)
    {
        if (_version < 400)
        {
            var f = Byte();
            note.Hammer = (f & 0x02) != 0;
            note.LetRing = (f & 0x08) != 0;
            if ((f & 0x01) != 0) note.Bend = ReadBend();
            if ((f & 0x10) != 0) Skip(4); // grace note
            if ((f & 0x04) != 0) note.SlideFlags = 1;
            return;
        }
        var flags1 = Byte();
        var flags2 = Byte();
        note.Hammer = (flags1 & 0x02) != 0;
        note.LetRing = (flags1 & 0x08) != 0;
        note.Staccato = (flags2 & 0x01) != 0;
        note.PalmMute = (flags2 & 0x02) != 0;
        note.Vibrato |= (flags2 & 0x40) != 0;
        if ((flags1 & 0x01) != 0) note.Bend = ReadBend();
        if ((flags1 & 0x10) != 0) Skip(_version >= 500 ? 5 : 4); // grace note
        if ((flags2 & 0x04) != 0) Byte(); // tremolo picking
        if ((flags2 & 0x08) != 0)
        {
            if (_version >= 500) note.SlideFlags = Byte() & 0x3F; // the same flags as Guitar Pro 6–8
            else note.SlideFlags = SByte() switch { 1 => 1, 2 => 2, 3 => 4, 4 => 8, -1 => 16, -2 => 32, _ => 0 };
        }
        if ((flags2 & 0x10) != 0) ReadHarmonic(note);
        if ((flags2 & 0x20) != 0) Skip(2); // trill
    }

    private void ReadHarmonic(Note note)
    {
        var type = SByte();
        if (_version >= 500)
        {
            (note.Harmonic, note.HarmonicFret) = type switch
            {
                1 => ((string?)"Natural", (double)note.Fret),
                2 => ("Artificial", 12),
                3 => ("Tap", 12),
                4 => ("Pinch", 12),
                5 => ("Semi", 12),
                _ => (null, 0.0),
            };
            if (type == 2) Skip(3); // the harmonic's note, accidental and octave
            if (type == 3) note.HarmonicFret = Byte() - note.Fret is var above and >= 2 ? above : 12; // the fret it is tapped at
            return;
        }
        (note.Harmonic, note.HarmonicFret) = type switch
        {
            1 => ((string?)"Natural", (double)note.Fret),
            3 => ("Tap", 12),
            4 => ("Pinch", 12),
            5 => ("Semi", 12),
            15 => ("Artificial", 5),
            17 => ("Artificial", 7),
            22 => ("Artificial", 12),
            _ => (null, 0.0),
        };
    }

    /// <summary>A bend: Guitar Pro 3–5 count positions in sixtieths of the note and values in 1/25 of a semitone.</summary>
    private List<(double, double)> ReadBend()
    {
        Byte(); // type
        Int(); // value
        var count = Int();
        if (count is < 0 or > 100) throw new InvalidDataException("Damaged Guitar Pro 3–5 file");
        var points = new List<(double, double)>();
        for (var i = 0; i < count; i++)
        {
            var position = Int();
            var value = Int();
            Byte(); // vibrato
            points.Add((Math.Clamp(position / 60.0 * 100, 0, 100), value)); // 100 = a whole tone in both
        }
        return points;
    }

    private void SkipChord()
    {
        if (_version >= 500) { Skip(17); ByteString(21); Skip(4); Skip(4 + 7 * 4); Skip(1 + 5); Skip(26); return; }
        if (Byte() != 0)
        {
            if (_version >= 400) { Skip(16); ByteString(21); Skip(4); Skip(4 + 7 * 4); Skip(1 + 5); Skip(26); }
            else { Skip(25); ByteString(34); Skip(4 + 6 * 4); Skip(36); }
            return;
        }
        IntByteString(); // name
        var firstFret = Int();
        if (firstFret > 0) Skip((_version >= 406 ? 7 : 6) * 4);
    }

    // ---- reading bytes ----

    private byte Byte() => _data[_at++];
    private sbyte SByte() => unchecked((sbyte)_data[_at++]);
    private short Short() { var v = BitConverter.ToInt16(_data, _at); _at += 2; return v; }
    private int Int() { var v = BitConverter.ToInt32(_data, _at); _at += 4; return v; }

    private void Skip(int count)
    {
        if (count < 0 || _at + count > _data.Length) throw new ArgumentOutOfRangeException(nameof(count));
        _at += count;
    }

    /// <summary>A string in a field of fixed size: its length in a byte, then the field.</summary>
    private string ByteString(int size)
    {
        var length = Math.Min(Byte(), size);
        var text = Text(_at, length);
        Skip(size);
        return text;
    }

    /// <summary>A string: an int that isn't used, a byte with its length, then the text.</summary>
    private string IntUnusedString()
    {
        Skip(4);
        var length = Byte();
        var text = Text(_at, length);
        Skip(length);
        return text;
    }

    /// <summary>A string with an int giving the field's size (length + 1), then a byte with its length.</summary>
    private string IntByteString()
    {
        var size = Int();
        if (size <= 0) return "";
        var length = Byte();
        var text = Text(_at, Math.Min(length, size - 1));
        Skip(size - 1);
        return text;
    }

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    /// <summary>Text as newer programs write it (UTF-8), or else as Guitar Pro itself did (one byte a letter).</summary>
    private string Text(int at, int length)
    {
        if (length <= 0) return "";
        length = Math.Min(length, _data.Length - at);
        string text;
        try { text = StrictUtf8.GetString(_data, at, length); }
        catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(_data, at, length); }
        return text.TrimEnd('\0').Trim();
    }

    // ---- written out as Guitar Pro 6–8 XML ----

    private static class Gpif
    {
        public static XElement Write(string title, string artist, int tempo, List<Header> headers, List<Track> tracks,
            List<List<List<Beat>>[]> bars)
        {
            var masterBars = new XElement("MasterBars");
            var barTable = new XElement("Bars");
            var voiceTable = new XElement("Voices");
            var beatTable = new XElement("Beats");
            var noteTable = new XElement("Notes");
            var rhythmTable = new XElement("Rhythms");
            var rhythms = new Dictionary<(int, bool, int), int>();
            var automations = new XElement("Automations", Tempo(0, 0, tempo));
            int barId = 0, voiceId = 0, beatId = 0, noteId = 0;
            // the last note on each string of each track: a tie takes its fret, a hammer-on marks the next one
            var lastFret = new Dictionary<(int Track, int String), int>();
            var hammered = new HashSet<(int Track, int String)>();

            for (var b = 0; b < headers.Count; b++)
            {
                var header = headers[b];
                var barIds = new List<int>();
                for (var t = 0; t < tracks.Count; t++)
                {
                    var track = tracks[t];
                    var voiceIds = new List<string>();
                    for (var v = 0; v < bars[b][t].Count; v++)
                    {
                        var beats = bars[b][t][v];
                        if (v > 0 && beats.All(x => x.Empty)) continue; // an unused second voice
                        var beatIds = new List<int>();
                        var position = 0.0;
                        foreach (var beat in beats)
                        {
                            var key = (beat.Value, beat.Dotted, beat.Tuplet);
                            if (!rhythms.TryGetValue(key, out var rhythm))
                            {
                                rhythm = rhythms.Count;
                                rhythms[key] = rhythm;
                                rhythmTable.Add(Rhythm(rhythm, beat));
                            }
                            var notes = new List<int>();
                            if (!beat.Empty)
                                foreach (var note in beat.Notes)
                                {
                                    var stringIndex = track.TuningHighToLow.Length - note.String; // 0 = the lowest string
                                    var at = (t, note.String);
                                    if (note.Tie && lastFret.TryGetValue(at, out var tiedFret)) note.Fret = tiedFret;
                                    lastFret[at] = note.Fret;
                                    var legato = hammered.Remove(at);
                                    if (note.Hammer) hammered.Add(at);
                                    var midi = track.Percussion ? note.Fret : track.TuningHighToLow[note.String - 1] + note.Fret;
                                    noteTable.Add(NoteXml(noteId, note, stringIndex, midi, legato));
                                    notes.Add(noteId++);
                                }
                            if (v == 0 && t == 0 && beat.Tempo is { } changed)
                                automations.Add(Tempo(b, position / (header.Numerator / (double)header.Denominator), changed));
                            var beatXml = new XElement("Beat", new XAttribute("id", beatId), new XElement("Rhythm", new XAttribute("ref", rhythm)));
                            if (notes.Count > 0) beatXml.Add(new XElement("Notes", string.Join(" ", notes)));
                            beatTable.Add(beatXml);
                            beatIds.Add(beatId++);
                            position += Length(beat);
                        }
                        voiceTable.Add(new XElement("Voice", new XAttribute("id", voiceId), new XElement("Beats", string.Join(" ", beatIds))));
                        voiceIds.Add((voiceId++).ToString(CultureInfo.InvariantCulture));
                    }
                    while (voiceIds.Count < 4) voiceIds.Add("-1");
                    barTable.Add(new XElement("Bar", new XAttribute("id", barId), new XElement("Voices", string.Join(" ", voiceIds))));
                    barIds.Add(barId++);
                }
                masterBars.Add(MasterBar(header, barIds));
            }

            return new XElement("GPIF",
                new XElement("Score", new XElement("Title", new XCData(title)), new XElement("Artist", new XCData(artist))),
                new XElement("MasterTrack", automations),
                new XElement("Tracks", tracks.Select((t, i) => TrackXml(i, t))),
                masterBars, barTable, voiceTable, beatTable, noteTable, rhythmTable);
        }

        private static double Length(Beat beat)
        {
            var length = 1.0 / beat.Value * (beat.Dotted ? 1.5 : 1);
            if (beat.Tuplet > 1) length *= TupletIn(beat.Tuplet) / (double)beat.Tuplet;
            return length;
        }

        /// <summary>How many plain notes a tuplet takes the time of: 3 in 2, 5 in 4, 9 in 8…</summary>
        private static int TupletIn(int notes) => notes switch { 3 => 2, 5 or 6 or 7 => 4, >= 9 and <= 13 => 8, _ => Math.Max(1, notes - 1) };

        private static XElement Tempo(int bar, double position, int bpm) => new("Automation",
            new XElement("Type", "Tempo"), new XElement("Linear", "false"), new XElement("Bar", bar),
            new XElement("Position", position.ToString(CultureInfo.InvariantCulture)), new XElement("Visible", "true"),
            new XElement("Value", $"{bpm} 2"));

        private static XElement Rhythm(int id, Beat beat)
        {
            var rhythm = new XElement("Rhythm", new XAttribute("id", id), new XElement("NoteValue", beat.Value switch
            {
                1 => "Whole", 2 => "Half", 4 => "Quarter", 8 => "Eighth", 16 => "16th", 32 => "32nd", 64 => "64th", _ => "128th",
            }));
            if (beat.Dotted) rhythm.Add(new XElement("AugmentationDot", new XAttribute("count", 1)));
            if (beat.Tuplet > 1) rhythm.Add(new XElement("PrimaryTuplet", new XAttribute("num", beat.Tuplet), new XAttribute("den", TupletIn(beat.Tuplet))));
            return rhythm;
        }

        private static XElement MasterBar(Header header, List<int> barIds)
        {
            var bar = new XElement("MasterBar", new XElement("Time", $"{header.Numerator}/{header.Denominator}"));
            if (header.RepeatStart || header.RepeatCount > 0)
                bar.Add(new XElement("Repeat", new XAttribute("start", header.RepeatStart ? "true" : "false"),
                    new XAttribute("end", header.RepeatCount > 0 ? "true" : "false"), new XAttribute("count", Math.Max(header.RepeatCount, 0))));
            if (header.Endings != 0)
                bar.Add(new XElement("AlternateEndings", string.Join(" ", Enumerable.Range(1, 8).Where(n => (header.Endings & (1 << (n - 1))) != 0))));
            if (!string.IsNullOrWhiteSpace(header.Marker))
                bar.Add(new XElement("Section", new XElement("Letter", new XCData("")), new XElement("Text", new XCData(header.Marker))));
            bar.Add(new XElement("Bars", string.Join(" ", barIds)));
            return bar;
        }

        private static XElement TrackXml(int id, Track track)
        {
            var type = track.Percussion ? "drumKit"
                : track.Program is >= 32 and <= 39 ? "electricBass"
                : track.Program is 24 ? "nylonGuitar"
                : track.Program is 25 ? "steelGuitar"
                : track.Program is >= 26 and <= 31 ? "electricGuitar"
                : track.Program is >= 0 and <= 7 ? "piano"
                : track.Program is >= 80 and <= 95 ? "leadSynthesizer"
                : "other";
            var pitches = track.TuningHighToLow.Reverse().Select(p => p.ToString(CultureInfo.InvariantCulture));
            return new XElement("Track", new XAttribute("id", id),
                new XElement("Name", new XCData(track.Name)),
                new XElement("InstrumentSet", new XElement("Type", type)),
                new XElement("Properties", new XElement("Property", new XAttribute("name", "Tuning"), new XElement("Pitches", string.Join(" ", pitches)))));
        }

        private static XElement NoteXml(int id, Note note, int stringIndex, int midi, bool legato)
        {
            var xml = new XElement("Note", new XAttribute("id", id));
            if (note.Tie) xml.Add(new XElement("Tie", new XAttribute("origin", "false"), new XAttribute("destination", "true")));
            if (note.LetRing) xml.Add(new XElement("LetRing"));
            if (note.Vibrato) xml.Add(new XElement("Vibrato", "Slight"));
            if (note.Ghost) xml.Add(new XElement("AntiAccent", "Normal"));
            var accent = (note.Staccato ? 1 : 0) | (note.HeavyAccent ? 4 : 0) | (note.Accent ? 8 : 0);
            if (accent != 0) xml.Add(new XElement("Accent", accent));

            var props = new XElement("Properties",
                Property("String", new XElement("String", stringIndex)),
                Property("Fret", new XElement("Fret", Math.Max(note.Fret, 0))),
                Property("Midi", new XElement("Number", midi)));
            if (note.PalmMute) props.Add(Property("PalmMuted", new XElement("Enable")));
            if (note.Dead) props.Add(Property("Muted", new XElement("Enable")));
            if (legato) props.Add(Property("HopoDestination", new XElement("Enable")));
            if (note.Hammer) props.Add(Property("HopoOrigin", new XElement("Enable")));
            if (note.SlideFlags != 0) props.Add(Property("Slide", new XElement("Flags", note.SlideFlags)));
            if (note.Harmonic is { } harmonic)
            {
                props.Add(Property("Harmonic", new XElement("Enable")));
                props.Add(Property("HarmonicType", new XElement("HType", harmonic)));
                props.Add(Property("HarmonicFret", new XElement("HFret", note.HarmonicFret.ToString(CultureInfo.InvariantCulture))));
            }
            if (note.Bend is { Count: > 0 } bend)
            {
                var first = bend[0];
                var last = bend[^1];
                var peak = bend.MaxBy(p => Math.Abs(p.Value));
                props.Add(Property("Bended", new XElement("Enable")));
                props.Add(Float("BendOriginOffset", first.Offset), Float("BendOriginValue", first.Value));
                if (bend.Count > 2)
                    props.Add(Float("BendMiddleOffset1", peak.Offset), Float("BendMiddleOffset2", peak.Offset), Float("BendMiddleValue", peak.Value));
                props.Add(Float("BendDestinationOffset", last.Offset), Float("BendDestinationValue", last.Value));
            }
            xml.Add(props);
            return xml;
        }

        private static XElement Property(string name, XElement value) => new("Property", new XAttribute("name", name), value);

        private static XElement Float(string name, double value) =>
            Property(name, new XElement("Float", value.ToString("0.###", CultureInfo.InvariantCulture)));
    }
}
