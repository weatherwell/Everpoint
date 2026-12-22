using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Everpoint.Core.Import;

/// <summary>
/// Guitar Pro 6 files (.gpx): a small file system of 4 KB sectors ("BCFS"), usually compressed ("BCFZ"), with the
/// same score.gpif XML inside that Guitar Pro 7/8 keeps in a ZIP.
/// </summary>
internal static class GpxContainer
{
    private const int SectorSize = 0x1000;

    public static bool Matches(ReadOnlySpan<byte> start) => start.Length >= 4 && (start[..4].SequenceEqual("BCFZ"u8) || start[..4].SequenceEqual("BCFS"u8));

    /// <summary>The files inside, by name (score.gpif, misc.xml…).</summary>
    public static Dictionary<string, byte[]> Read(byte[] data)
    {
        if (!Matches(data)) throw new InvalidDataException("Not a Guitar Pro 6 file");
        var fileSystem = data.AsSpan(0, 4).SequenceEqual("BCFZ"u8) ? Decompress(data) : data;
        if (!fileSystem.AsSpan(0, 4).SequenceEqual("BCFS"u8)) throw new InvalidDataException("Damaged Guitar Pro 6 file");
        return Files(fileSystem.AsSpan(4).ToArray());
    }

    /// <summary>
    /// The BCFZ compression: after the header and the unpacked length, a stream of bits (highest bit first). A 0 bit
    /// is followed by a 2-bit count of plain bytes; a 1 bit by a 4-bit word size and then an offset and a length of
    /// that many bits (lowest bit first), copying bytes from that far back in what is already unpacked.
    /// </summary>
    internal static byte[] Decompress(byte[] data)
    {
        var expected = BitConverter.ToInt32(data, 4);
        var output = new List<byte>(Math.Max(expected, 0));
        var bits = new BitReader(data, 8);
        while (output.Count < expected && !bits.AtEnd)
        {
            if (bits.Read(1) == 1)
            {
                var wordSize = bits.Read(4);
                var offset = bits.ReadReversed(wordSize);
                var length = bits.ReadReversed(wordSize);
                var from = output.Count - offset;
                if (offset <= 0 || from < 0) break;
                var take = Math.Min(offset, length);
                for (var i = 0; i < take; i++) output.Add(output[from + i]);
            }
            else
            {
                var count = bits.ReadReversed(2);
                for (var i = 0; i < count && !bits.AtEnd; i++) output.Add((byte)bits.Read(8));
            }
        }
        return [.. output];
    }

    /// <summary>
    /// The file system: every sector that starts with 2 is a file entry (name at +4, size at +0x8C, the numbers of its
    /// data sectors from +0x94 up to a 0).
    /// </summary>
    private static Dictionary<string, byte[]> Files(byte[] data)
    {
        var files = new Dictionary<string, byte[]>();
        for (var offset = SectorSize; offset + 0x94 < data.Length; offset += SectorSize)
        {
            if (BitConverter.ToInt32(data, offset) != 2) continue;
            var name = Encoding.ASCII.GetString(data, offset + 4, 127).Split('\0')[0];
            var size = BitConverter.ToInt32(data, offset + 0x8C);
            var content = new List<byte>(Math.Max(size, 0));
            for (var pointer = offset + 0x94; pointer + 4 <= data.Length; pointer += 4)
            {
                var sector = BitConverter.ToInt32(data, pointer);
                if (sector == 0) break;
                var start = sector * SectorSize;
                if (start >= data.Length) break;
                content.AddRange(data.AsSpan(start, Math.Min(SectorSize, data.Length - start)).ToArray());
            }
            files[name] = content.Take(Math.Max(size, 0)).ToArray();
        }
        return files;
    }

    /// <summary>
    /// Guitar Pro 6 leaves out two things that Guitar Pro 7/8 write and the reader relies on: the instrument's kind
    /// (it names a sound instead, such as "s-gtr6") and each note's pitch (only string and fret). Both are added here.
    /// </summary>
    public static XElement Normalize(XElement root)
    {
        var tracks = root.Element("Tracks")?.Elements("Track").ToList() ?? [];
        var tunings = new List<int[]>();
        foreach (var track in tracks)
        {
            var sound = track.Element("Instrument")?.Attribute("ref")?.Value ?? "";
            if (track.Element("InstrumentSet") is null)
                track.Add(new XElement("InstrumentSet", new XElement("Type", InstrumentType(sound))));
            tunings.Add(track.Descendants("Property").FirstOrDefault(p => p.Attribute("name")?.Value == "Tuning")?.Element("Pitches")?.Value
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => int.TryParse(p, out var v) ? v : 0).ToArray() ?? []);
        }

        Dictionary<string, XElement> Table(string name) =>
            root.Element(name)?.Elements().Where(e => e.Attribute("id") is not null).ToDictionary(e => e.Attribute("id")!.Value) ?? [];
        var bars = Table("Bars");
        var voices = Table("Voices");
        var beats = Table("Beats");
        var notes = Table("Notes");
        var done = new HashSet<string>();
        foreach (var masterBar in root.Element("MasterBars")?.Elements("MasterBar") ?? [])
        {
            var barIds = GuitarProFile.Ids(masterBar.Element("Bars")?.Value);
            for (var t = 0; t < barIds.Count && t < tunings.Count; t++)
            {
                if (!bars.TryGetValue(barIds[t], out var bar)) continue;
                foreach (var voiceId in GuitarProFile.Ids(bar.Element("Voices")?.Value))
                {
                    if (!voices.TryGetValue(voiceId, out var voice)) continue;
                    foreach (var beatId in GuitarProFile.Ids(voice.Element("Beats")?.Value))
                    {
                        if (!beats.TryGetValue(beatId, out var beat)) continue;
                        foreach (var noteId in GuitarProFile.Ids(beat.Element("Notes")?.Value))
                            if (done.Add(noteId) && notes.TryGetValue(noteId, out var note)) AddPitch(note, tunings[t]);
                    }
                }
            }
        }
        return root;
    }

    private static void AddPitch(XElement note, int[] tuning)
    {
        var props = note.Element("Properties");
        if (props is null) return;
        string? Value(string name, string child) =>
            props.Elements("Property").FirstOrDefault(p => p.Attribute("name")?.Value == name)?.Element(child)?.Value.Trim();
        if (Value("Midi", "Number") is not null) return;
        int midi;
        if (int.TryParse(Value("String", "String"), out var stringIndex) && int.TryParse(Value("Fret", "Fret"), out var fret))
        {
            if (stringIndex < 0 || stringIndex >= tuning.Length) return;
            midi = tuning[stringIndex] + fret;
        }
        else if (int.TryParse(Value("Element", "Element"), out var element)) // a drum: which one and how it's hit
            midi = Drum(element, int.TryParse(Value("Variation", "Variation"), out var v) ? v : 0);
        else if (int.TryParse(Value("Octave", "Number"), out var octave)) // voices, keys and the like: no strings
            midi = octave * 12 + (int.TryParse(Value("Tone", "Step"), out var tone) ? tone : 0);
        else return;
        props.Add(new XElement("Property", new XAttribute("name", "Midi"),
            new XElement("Number", midi.ToString(CultureInfo.InvariantCulture))));
    }

    /// <summary>
    /// The General MIDI drum of a Guitar Pro 6 kit piece (element) and the way it is hit (variation),
    /// as alphaTab worked them out.
    /// </summary>
    private static int Drum(int element, int variation)
    {
        int[][] kit =
        [
            [36, 36, 36], // kick
            [38, 38, 37], // snare: hit, rim shot, side stick
            [56, 56, 56], [56, 56, 56], [56, 56, 56], // cowbells
            [41, 41, 41], [45, 45, 45], [47, 47, 47], [48, 48, 48], [50, 50, 50], // toms, low to high
            [42, 46, 46], // hi-hat: closed, half, open
            [44, 44, 44], // pedal hi-hat
            [57, 57, 57], [49, 49, 49], // crashes
            [55, 55, 55], // splash
            [51, 51, 53], // ride: middle, edge, bell
            [52, 52, 52], // china
        ];
        if (element < 0 || element >= kit.Length) return 38;
        return kit[element][variation is >= 0 and < 3 ? variation : 0];
    }

    /// <summary>The kind of instrument from the name of a Guitar Pro 6 sound.</summary>
    private static string InstrumentType(string sound) => sound switch
    {
        _ when sound.StartsWith("e-gtr", StringComparison.Ordinal) => "electricGuitar",
        _ when sound.StartsWith("s-gtr", StringComparison.Ordinal) => "steelGuitar",
        _ when sound.StartsWith("n-gtr", StringComparison.Ordinal) || sound.StartsWith("c-gtr", StringComparison.Ordinal) => "nylonGuitar",
        _ when sound.Contains("gtr", StringComparison.Ordinal) => "electricGuitar",
        _ when sound.StartsWith("e-bass", StringComparison.Ordinal) => "electricBass",
        _ when sound.Contains("bass", StringComparison.Ordinal) => "acousticBass",
        _ when sound.StartsWith("drm", StringComparison.Ordinal) => "drumKit",
        _ when sound.Contains("piano", StringComparison.Ordinal) => "piano",
        _ => "other",
    };

    private sealed class BitReader(byte[] data, int start)
    {
        private int _position = start * 8;

        public bool AtEnd => _position >= data.Length * 8;

        private int Bit()
        {
            if (AtEnd) return 0;
            var bit = (data[_position / 8] >> (7 - _position % 8)) & 1;
            _position++;
            return bit;
        }

        /// <summary>Highest bit first.</summary>
        public int Read(int count)
        {
            var value = 0;
            for (var i = 0; i < count; i++) value = (value << 1) | Bit();
            return value;
        }

        /// <summary>Lowest bit first.</summary>
        public int ReadReversed(int count)
        {
            var value = 0;
            for (var i = 0; i < count; i++) value |= Bit() << i;
            return value;
        }
    }
}
