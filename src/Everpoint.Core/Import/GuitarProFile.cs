using Everpoint.Core.Localization;
using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;

namespace Everpoint.Core.Import;

/// <summary>A track in a Guitar Pro file, as offered in the "pick a track" list.</summary>
public sealed record GpTrack(int Index, string Name, string InstrumentType, IReadOnlyList<int> Tuning)
{
    /// <summary>Six-string guitars can be shown on our neck as they are.</summary>
    public bool IsSixStringGuitar => Tuning.Count == 6 && InstrumentType.Contains("Guitar", StringComparison.OrdinalIgnoreCase);

    public bool IsStandardTuning => Tuning.SequenceEqual(Model.Tuning.Standard.OpenStringsMidi);
}

/// <summary>
/// Reads Guitar Pro files. Guitar Pro 7/8 (.gp) is a ZIP archive whose Content/score.gpif is XML; Guitar Pro 6 (.gpx,
/// see <see cref="GpxContainer"/>) keeps the same XML in its own container, and Guitar Pro 3–5 are turned into it
/// (<see cref="LegacyGuitarPro"/>).
/// The XML is a set of tables that point at each other by id:
/// MasterBars (time signature, one bar id per track) → Bars → Voices → Beats (rhythm + notes) → Notes (string, fret, effects).
/// We take the first voice of one track and turn it into a <see cref="Phrase"/>.
/// </summary>
public sealed class GuitarProFile
{
    private readonly XElement _root;
    private readonly Dictionary<string, XElement> _bars, _voices, _beats, _notes, _rhythms;

    private GuitarProFile(XElement root, IReadOnlyDictionary<string, byte[]>? otherFiles = null)
    {
        _root = root;
        OtherFiles = otherFiles ?? new Dictionary<string, byte[]>();
        _bars = Index("Bars");
        _voices = Index("Voices");
        _beats = Index("Beats");
        _notes = Index("Notes");
        _rhythms = Index("Rhythms");

        var score = root.Element("Score");
        Title = Clean(score?.Element("Title")?.Value) ?? CoreText.Gp_Untitled;
        Artist = Clean(score?.Element("Artist")?.Value);
        Tempo = ReadTempo();
        Tracks = root.Element("Tracks")?.Elements("Track").Select((t, i) => new GpTrack(
            i,
            Clean(t.Element("Name")?.Value) ?? Loc.Format(CoreText.Gp_Track, i + 1),
            t.Element("InstrumentSet")?.Element("Type")?.Value ?? "",
            ReadTuning(t))).ToList() ?? [];
    }

    public string Title { get; }
    public string? Artist { get; }
    public int Tempo { get; }
    public IReadOnlyList<GpTrack> Tracks { get; }

    /// <summary>The whole score, as read: export starts from a copy of it.</summary>
    internal XElement Root => _root;

    /// <summary>What else lies in the archive (page layout, sound settings…): name → contents, handed on by export.</summary>
    internal IReadOnlyDictionary<string, byte[]> OtherFiles { get; }

    public int BarCount => _root.Element("MasterBars")?.Elements("MasterBar").Count() ?? 0;

    /// <summary>The file types the importer reads, by extension.</summary>
    public static readonly IReadOnlyList<string> Extensions = [".gp", ".gpx", ".gp5", ".gp4", ".gp3"];

    /// <summary>
    /// Opens a Guitar Pro file: 7/8 (.gp), 6 (.gpx) or 3–5 (.gp3/.gp4/.gp5), told apart by their contents, not the name.
    /// Throws <see cref="StorageException"/> if it isn't one we can read.
    /// </summary>
    public static GuitarProFile Open(string path)
    {
        try
        {
            var start = new byte[64];
            int read;
            using (var file = File.OpenRead(path)) read = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            var head = start.AsSpan(0, read);
            if (GpxContainer.Matches(head))
            {
                var files = GpxContainer.Read(File.ReadAllBytes(path));
                if (!files.Remove("score.gpif", out var gpif)) throw new InvalidDataException("No score.gpif inside");
                using var gpifStream = new MemoryStream(gpif);
                return new GuitarProFile(GpxContainer.Normalize(XDocument.Load(gpifStream).Root!));
            }
            if (LegacyGuitarPro.Matches(head)) return new GuitarProFile(LegacyGuitarPro.Read(File.ReadAllBytes(path)));

            using var zip = ZipFile.OpenRead(path);
            var entry = zip.GetEntry("Content/score.gpif")
                        ?? throw new InvalidDataException("No Content/score.gpif inside — not a Guitar Pro 7/8 file");
            using var stream = entry.Open();
            var score = XDocument.Load(stream).Root!;
            var others = new Dictionary<string, byte[]>();
            foreach (var other in zip.Entries.Where(e => e != entry && e.Name != ""))
            {
                using var from = other.Open();
                using var to = new MemoryStream();
                from.CopyTo(to);
                others[other.FullName] = to.ToArray();
            }
            return new GuitarProFile(score, others);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            throw new StorageException(CoreText.Error_NotGuitarPro, ex);
        }
    }

    /// <summary>For tests: reads the XML directly.</summary>
    public static GuitarProFile FromXml(string gpif) => new(XDocument.Parse(gpif).Root!);

    /// <summary>The track as a phrase: notes, rests, chords, ties, bends, vibrato; bars with their time signatures.</summary>
    public Phrase ToPhrase(int trackIndex)
    {
        if (trackIndex < 0 || trackIndex >= Tracks.Count)
            throw new ArgumentOutOfRangeException(nameof(trackIndex));

        var bars = ReadBars(trackIndex);
        var name = Artist is null ? $"{Title} — {Tracks[trackIndex].Name}" : $"{Artist} – {Title} — {Tracks[trackIndex].Name}";
        return new Phrase(bars.SelectMany(b => b.Steps.Select(s => s.Step)).ToList(), PhraseTempo, 4, bars.Select(b => b.Bar).ToList(), name);
    }

    /// <summary>The tempo a track's phrase gets.</summary>
    public int PhraseTempo => Math.Clamp(Tempo, 20, 300);

    /// <summary>A bar as it is played: which bar of the file it is, and its steps, each with the beats it was read from
    /// (grace notes before it included; none = a rest that fills the bar up).</summary>
    internal sealed record PlayedBar(int Index, PhraseBar Bar, IReadOnlyList<(PhraseStep Step, IReadOnlyList<string> BeatIds)> Steps);

    /// <summary>A track's bars in playing order, repeats written out.</summary>
    internal IReadOnlyList<PlayedBar> ReadBars(int trackIndex)
    {
        var result = new List<PlayedBar>();
        PhraseStep? previous = null;
        _pendingSlides.Clear();
        var masterBars = _root.Element("MasterBars")!.Elements("MasterBar").ToList();
        foreach (var index in PlayOrder(masterBars))
        {
            var masterBar = masterBars[index];
            var (num, den) = TimeOf(index, masterBar);
            var steps = new List<(PhraseStep, IReadOnlyList<string>)>();
            var barIds = Ids(masterBar.Element("Bars")?.Value);
            var missing = new Fraction(num, den);
            if (trackIndex < barIds.Count && _bars.TryGetValue(barIds[trackIndex], out var bar))
            {
                // first voice that exists
                var voiceId = Ids(bar.Element("Voices")?.Value).FirstOrDefault(v => v != "-1");
                if (voiceId is not null && _voices.TryGetValue(voiceId, out var voice))
                {
                    var from = new List<string>();
                    foreach (var beatId in Ids(voice.Element("Beats")?.Value))
                    {
                        if (!_beats.TryGetValue(beatId, out var beat)) continue;
                        from.Add(beatId);
                        if (beat.Element("GraceNotes") is not null) continue; // grace notes take no time
                        if (missing <= Fraction.Zero) break; // the bar is full: what is left over isn't played
                        var step = ReadBeat(beat, previous);
                        // a rest for a whole bar is written as a whole rest in any meter: it ends with the bar
                        if (missing < step.Duration) step = step with { Duration = missing.ToDuration() };
                        steps.Add((step, from));
                        from = [];
                        previous = step;
                        missing -= step.Duration;
                    }
                }
            }
            // an empty or short bar is padded with a rest so bar lines stay in place
            if (missing > Fraction.Zero)
            {
                previous = PhraseStep.Rest(missing.ToDuration());
                steps.Add((previous, []));
            }
            result.Add(new PlayedBar(index, new PhraseBar(num, den, Clean(masterBar.Element("Section")?.Element("Text")?.Value),
                TempoAtBar(index) / Tempo), steps));
        }
        return result;
    }

    /// <summary>
    /// Every other track of the song as a backing part (guitars, bass, drums, melodies), with repeats written out
    /// like the main part. All voices of a bar are read (drums often use two); grace notes are left out;
    /// a tied note just sounds longer. Tracks without any note are skipped.
    /// </summary>
    public IReadOnlyList<BackingTrack> BackingTracks(int exceptTrack)
    {
        var masterBars = _root.Element("MasterBars")!.Elements("MasterBar").ToList();
        var order = PlayOrder(masterBars);
        var result = new List<BackingTrack>();
        foreach (var track in Tracks)
        {
            if (track.Index == exceptTrack) continue;
            var hits = new List<BackingHit>();
            var ringing = new Dictionary<(int String, int Midi), int>(); // where a tie continues: index in hits
            var slides = new Dictionary<int, (int Midi, bool Legato)>();
            var barStart = 0.0;
            foreach (var index in order)
            {
                var masterBar = masterBars[index];
                var (num, den) = TimeOf(index, masterBar);
                var barIds = Ids(masterBar.Element("Bars")?.Value);
                if (track.Index < barIds.Count && _bars.TryGetValue(barIds[track.Index], out var bar))
                    foreach (var voiceId in Ids(bar.Element("Voices")?.Value).Where(v => v != "-1"))
                    {
                        if (!_voices.TryGetValue(voiceId, out var voice)) continue;
                        var at = barStart;
                        foreach (var beatId in Ids(voice.Element("Beats")?.Value))
                        {
                            if (!_beats.TryGetValue(beatId, out var beat) || beat.Element("GraceNotes") is not null) continue;
                            var length = ReadRhythm(beat.Element("Rhythm")?.Attribute("ref")?.Value).Value;
                            foreach (var noteId in Ids(beat.Element("Notes")?.Value))
                            {
                                if (!_notes.TryGetValue(noteId, out var note)) continue;
                                var props = Properties(note);
                                if (!int.TryParse(Prop(props, "Midi", "Number"), out var midi)) continue;
                                var stringIndex = int.TryParse(Prop(props, "String", "String"), out var s) ? s : -1;
                                var key = (stringIndex, midi);
                                var read = ReadStyle(note, props, stringIndex, 0, midi, slides);
                                if (note.Element("Tie")?.Attribute("destination")?.Value == "true" && ringing.TryGetValue(key, out var tied))
                                {
                                    hits[tied] = hits[tied] with
                                    {
                                        LengthWhole = at + length - hits[tied].StartWhole,
                                        Style = hits[tied].Style! with { SlideOut = read.SlideOut },
                                    };
                                    continue;
                                }
                                var style = new NoteStyle(read.LetRing, read.PalmMute, read.Dead, Legato: read.Legato, SlideFrom: read.SlideFrom,
                                    Accent: Math.Min(read.Accent, 0), SlideOut: read.SlideOut);
                                ringing[key] = hits.Count;
                                hits.Add(new BackingHit(at, length, midi, stringIndex, style));
                            }
                            at += length;
                        }
                    }
                barStart += num / (double)den;
            }
            if (hits.Count == 0) continue;
            var type = track.InstrumentType;
            var kind = type.Contains("drum", StringComparison.OrdinalIgnoreCase) || type.Contains("percussion", StringComparison.OrdinalIgnoreCase) ? BackingKind.Drums
                : type.Contains("bass", StringComparison.OrdinalIgnoreCase) ? BackingKind.Bass
                : type.Contains("guitar", StringComparison.OrdinalIgnoreCase) ? BackingKind.Guitar
                : BackingKind.Other;
            result.Add(new BackingTrack(track.Name, kind, [.. hits.OrderBy(h => h.StartWhole)], track.Index));
        }
        return result;
    }

    /// <summary>
    /// The order the bars are played in, with repeats written out: |: … :| plays the part as many times as its
    /// count says (twice by default), and alternate endings ("1.", "2.") are played only on their pass.
    /// A closing repeat without an opening one goes back to the start, or to just after the previous repeat.
    /// (D.C. / D.S. / coda jumps are not followed yet.)
    /// </summary>
    public static IReadOnlyList<int> PlayOrder(IReadOnlyList<XElement> masterBars)
    {
        var bars = masterBars.Select(b =>
        {
            var repeat = b.Element("Repeat");
            var endings = (b.Element("AlternateEndings")?.Value ?? "")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(e => int.TryParse(e, out var n) && n is >= 1 and <= 30 ? 1 << (n - 1) : 0)
                .Aggregate(0, (x, y) => x | y);
            return (Start: repeat?.Attribute("start")?.Value == "true",
                    End: repeat?.Attribute("end")?.Value == "true",
                    Count: int.TryParse(repeat?.Attribute("count")?.Value, out var c) && c >= 2 ? c : 2,
                    Endings: endings);
        }).ToList();

        // only the first bar of a longer ending carries its number: the rest, up to the closing repeat, belong to it
        var ending = -1;
        for (var i = 0; i < bars.Count; i++)
        {
            if (bars[i].Endings != 0) ending = i;
            else if (bars[i].Start) ending = -1;
            if (!bars[i].End) continue;
            if (ending >= 0)
                for (var j = ending + 1; j <= i; j++) bars[j] = bars[j] with { Endings = bars[ending].Endings };
            ending = -1;
        }

        var order = new List<int>();
        var groupStart = 0; // where the current repeated part begins
        var pass = 1;       // which time through it this is
        for (var i = 0; i < bars.Count && order.Count < 20_000;)
        {
            var bar = bars[i];
            if (bar.Start && i != groupStart) { groupStart = i; pass = 1; }
            if (bar.Endings != 0 && (bar.Endings & (1 << Math.Min(pass - 1, 30))) == 0) { i++; continue; } // another pass's ending
            order.Add(i);
            if (bar.End && pass < bar.Count) { pass++; i = groupStart; continue; }
            if (bar.End) { groupStart = i + 1; pass = 1; }
            i++;
        }
        return order;
    }

    // ---- beats and notes ----

    private PhraseStep ReadBeat(XElement beat, PhraseStep? previous)
    {
        var duration = ReadRhythm(beat.Element("Rhythm")?.Attribute("ref")?.Value);
        var notes = new List<VoicingNote>();
        var marks = new List<string>();
        var allTiedIn = true;

        foreach (var noteId in Ids(beat.Element("Notes")?.Value))
        {
            if (!_notes.TryGetValue(noteId, out var note)) continue;
            var props = Properties(note);
            if (!int.TryParse(Prop(props, "String", "String"), out var stringIndex) ||
                !int.TryParse(Prop(props, "Fret", "Fret"), out var fret) ||
                !int.TryParse(Prop(props, "Midi", "Number"), out var midi)) continue;
            if (notes.Any(n => n.StringIndex == stringIndex)) continue; // one note per string
            var style = ReadStyle(note, props, stringIndex, fret, midi, _pendingSlides);
            notes.Add(new VoicingNote(stringIndex, fret, midi, style, fret > 0 ? ReadTechnique(note, props) : null));
            foreach (var m in style.Marks) if (!marks.Contains(m)) marks.Add(m);

            if (note.Element("Tie")?.Attribute("destination")?.Value != "true") allTiedIn = false;
        }

        var tied = notes.Count > 0 && allTiedIn && previous is { IsRest: false };
        return new PhraseStep(duration, notes.OrderBy(n => n.StringIndex).ToList(), tied,
            Marks: marks.Count == 0 ? null : string.Join(" ", marks));
    }

    /// <summary>Slides that lead into the next note on a string: string → (pitch it comes from, legato?).</summary>
    private readonly Dictionary<int, (int Midi, bool Legato)> _pendingSlides = [];

    /// <summary>
    /// How the note is played. Guitar Pro flags: Accent 1 = staccato, 4/8 = accents; AntiAccent = ghost note;
    /// Slide 1 = shift slide to the next note, 2 = legato slide to it, 4 = slide out downwards, 8 = upwards,
    /// 16 = slide in from below, 32 = from above.
    /// </summary>
    private NoteStyle ReadStyle(XElement note, Dictionary<string, XElement> props, int stringIndex, int fret, int midi,
        Dictionary<int, (int Midi, bool Legato)> pendingSlides)
    {
        var accentFlags = int.TryParse(note.Element("Accent")?.Value, out var a) ? a : 0;
        var slideFlags = int.TryParse(Prop(props, "Slide", "Flags"), out var f) ? f : 0;

        double slideFrom = (slideFlags & 16) != 0 ? -3 : (slideFlags & 32) != 0 ? 3 : 0;
        var legato = props.ContainsKey("HopoDestination");
        if (pendingSlides.Remove(stringIndex, out var from))
        {
            slideFrom = from.Midi - midi;
            legato |= from.Legato;
        }
        if ((slideFlags & 3) != 0) pendingSlides[stringIndex] = (midi, (slideFlags & 2) != 0);

        var harmonic = !props.ContainsKey("Harmonic") && !props.ContainsKey("HarmonicType") ? HarmonicKind.None // Guitar Pro 6 writes only the type
            : Enum.TryParse<HarmonicKind>(Prop(props, "HarmonicType", "HType"), ignoreCase: true, out var kind) ? kind
            : HarmonicKind.Natural;

        return new NoteStyle(
            LetRing: note.Element("LetRing") is not null,
            PalmMute: props.ContainsKey("PalmMuted"),
            Dead: props.ContainsKey("Muted"),
            Staccato: (accentFlags & 1) != 0,
            Legato: legato,
            SlideFrom: slideFrom,
            HarmonicShift: harmonic == HarmonicKind.None ? 0 : HarmonicShift(props, harmonic, fret),
            Accent: (accentFlags & 12) != 0 ? 1 : note.Element("AntiAccent") is not null ? -1 : 0,
            SlideOut: (slideFlags & 4) != 0 ? -1 : (slideFlags & 8) != 0 ? 1 : 0,
            Harmonic: harmonic);
    }

    /// <summary>
    /// Semitones a harmonic sounds above the fretted note. Touching the string at 1/n of its length
    /// gives the n-th harmonic (12·log2 n semitones above the open string): fret 12 → n = 2, fret 7 → 3, fret 5 → 4…
    /// </summary>
    private static int HarmonicShift(Dictionary<string, XElement> props, HarmonicKind kind, int fret)
    {
        var at = double.TryParse(Prop(props, "HarmonicFret", "HFret"), NumberStyles.Float, CultureInfo.InvariantCulture, out var h) ? h : 12;
        return Harmonics.Above(at) - (kind == HarmonicKind.Natural ? fret : 0); // natural: measured from the open string
    }

    /// <summary>Bend curve (values: 100 = a whole tone = 2 semitones; offsets: 0…100 % of the note) and vibrato.</summary>
    private static Articulation? ReadTechnique(XElement note, Dictionary<string, XElement> props)
    {
        var vibrato = note.Element("Vibrato") is not null;
        List<BendPoint>? curve = null;
        if (props.ContainsKey("Bended"))
        {
            curve = [];
            // Guitar Pro 6 may leave the offsets out: the start, the middle and the end of the note then
            void Add(string offsetName, string valueName, double usual)
            {
                if (!double.TryParse(Prop(props, offsetName, "Float"), NumberStyles.Float, CultureInfo.InvariantCulture, out var offset))
                    offset = usual;
                if (double.TryParse(Prop(props, valueName, "Float"), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    curve.Add(new BendPoint(offset / 100.0, value / 50.0));
            }
            Add("BendOriginOffset", "BendOriginValue", 0);
            if (props.ContainsKey("BendMiddleOffset1") || !props.ContainsKey("BendMiddleOffset2")) Add("BendMiddleOffset1", "BendMiddleValue", 50);
            if (props.ContainsKey("BendMiddleOffset2")) Add("BendMiddleOffset2", "BendMiddleValue", 50);
            Add("BendDestinationOffset", "BendDestinationValue", 100);
            curve = curve.OrderBy(p => p.Position).ToList();
            if (curve.Count == 0) curve = null;
        }
        return curve is null && !vibrato ? null : new Articulation(Vibrato: vibrato, Curve: curve);
    }

    private NoteDuration ReadRhythm(string? id)
    {
        if (id is null || !_rhythms.TryGetValue(id, out var r)) return NoteDuration.Quarter;
        var denominator = r.Element("NoteValue")?.Value switch
        {
            "Whole" => 1, "Half" => 2, "Quarter" => 4, "Eighth" => 8, "16th" => 16, "32nd" => 32, "64th" => 64, "128th" => 128,
            _ => 4,
        };
        var d = new NoteDuration(1, denominator);
        var dots = int.TryParse(r.Element("AugmentationDot")?.Attribute("count")?.Value, out var c) ? c : 0;
        if (dots == 1) d = new NoteDuration(3, denominator * 2);        // ♩. = 3/8
        else if (dots >= 2) d = new NoteDuration(7, denominator * 4);   // ♩.. = 7/16
        if (r.Element("PrimaryTuplet") is { } tuplet &&
            int.TryParse(tuplet.Attribute("num")?.Value, out var num) && int.TryParse(tuplet.Attribute("den")?.Value, out var den) && num > 0)
            d = new NoteDuration(d.Numerator * den, d.Denominator * num); // num notes in the time of den
        return d;
    }

    // ---- small XML helpers ----

    private Dictionary<string, XElement> Index(string table) =>
        _root.Element(table)?.Elements().Where(e => e.Attribute("id") is not null)
            .ToDictionary(e => e.Attribute("id")!.Value) ?? [];

    internal static List<string> Ids(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();

    private static Dictionary<string, XElement> Properties(XElement note) =>
        note.Element("Properties")?.Elements("Property")
            .Where(p => p.Attribute("name") is not null)
            .GroupBy(p => p.Attribute("name")!.Value)
            .ToDictionary(g => g.Key, g => g.First()) ?? [];

    private static string? Prop(Dictionary<string, XElement> props, string name, string child) =>
        props.TryGetValue(name, out var p) ? p.Element(child)?.Value.Trim() : null;

    private int ReadTempo() => (int)Math.Round(TempoChanges().FirstOrDefault() is { Bpm: > 0 } first ? first.Bpm : Phrase.DefaultTempo);

    /// <param name="At">Where it happens, in bars: 12.5 = in the middle of the 13th bar.</param>
    /// <param name="Gradual">From here the tempo moves evenly towards the next change.</param>
    private sealed record TempoChange(double At, double Bpm, bool Gradual);

    /// <summary>
    /// Tempo automations in quarter-note BPM, in order. The second number of a value is the beat unit
    /// (1 eighth, 2 quarter, 3 dotted quarter, 4 half, 5 dotted half).
    /// </summary>
    private List<TempoChange> TempoChanges()
    {
        var list = new List<TempoChange>();
        var bars = _root.Element("MasterBars")?.Elements("MasterBar").ToList() ?? [];
        foreach (var a in _root.Element("MasterTrack")?.Element("Automations")?.Elements("Automation") ?? [])
        {
            if (a.Element("Type")?.Value != "Tempo") continue;
            var parts = a.Element("Value")?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (parts.Length == 0 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var bpm) || bpm <= 0) continue;
            var unit = parts.Length > 1 && int.TryParse(parts[1], out var u) ? u : 2;
            var quarters = unit switch { 1 => 0.5, 3 => 1.5, 4 => 2, 5 => 3, _ => 1 };
            var bar = int.TryParse(a.Element("Bar")?.Value, out var b) ? b : 0;
            // a part of the bar (0…1), or ticks, 960 to a quarter note, as some programs write it
            _ = double.TryParse(a.Element("Position")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var position);
            if (position > 1)
            {
                var (num, den) = bar < bars.Count ? ParseTime(bars[bar].Element("Time")?.Value) : (4, 4);
                position /= 960 * 4.0 * num / den;
            }
            list.Add(new TempoChange(bar + Math.Clamp(position, 0, 1), bpm * quarters, a.Element("Linear")?.Value == "true"));
        }
        return list.OrderBy(t => t.At).ToList();
    }

    private List<TempoChange>? _tempoChanges;

    /// <summary>
    /// Quarter-note BPM of a bar. One that changes tempo on its way gets the steady tempo that takes exactly as long,
    /// so the song stays together with its recording.
    /// </summary>
    internal double TempoAtBar(int bar)
    {
        _tempoChanges ??= TempoChanges();
        var now = _tempoChanges.FindLastIndex(c => c.At <= bar + 1e-6);
        var steady = now < 0 || !_tempoChanges[now].Gradual || now + 1 == _tempoChanges.Count;
        if (steady && !_tempoChanges.Any(c => c.At > bar + 1e-6 && c.At < bar + 1 - 1e-6)) return now < 0 ? Tempo : _tempoChanges[now].Bpm;
        const int slices = 96;
        return slices / Enumerable.Range(0, slices).Sum(i => 1 / TempoAt(bar + (i + 0.5) / slices));
    }

    private double TempoAt(double at)
    {
        var now = _tempoChanges!.FindLastIndex(c => c.At <= at + 1e-6);
        if (now < 0) return Tempo;
        var change = _tempoChanges[now];
        if (!change.Gradual || now + 1 == _tempoChanges.Count) return change.Bpm;
        var next = _tempoChanges[now + 1];
        return change.Bpm + (next.Bpm - change.Bpm) * (at - change.At) / Math.Max(next.At - change.At, 1e-6);
    }

    /// <summary>
    /// The time signature a bar is played with. A pickup bar is written in the song's meter but lasts only as long as
    /// the notes in it.
    /// </summary>
    private (int Num, int Den) TimeOf(int index, XElement masterBar)
    {
        var (num, den) = ParseTime(masterBar.Element("Time")?.Value);
        if (index != 0 || _root.Element("MasterTrack")?.Element("Anacrusis") is null) return (num, den);
        var longest = Fraction.Zero;
        foreach (var barId in Ids(masterBar.Element("Bars")?.Value))
        {
            if (!_bars.TryGetValue(barId, out var bar)) continue;
            foreach (var voiceId in Ids(bar.Element("Voices")?.Value))
            {
                if (!_voices.TryGetValue(voiceId, out var voice)) continue;
                var length = Fraction.Zero;
                foreach (var beatId in Ids(voice.Element("Beats")?.Value))
                    if (_beats.TryGetValue(beatId, out var beat) && beat.Element("GraceNotes") is null)
                        length += ReadRhythm(beat.Element("Rhythm")?.Attribute("ref")?.Value);
                if (longest < length) longest = length;
            }
        }
        if (longest <= Fraction.Zero || !(longest < new Fraction(num, den))) return (num, den);
        var played = longest.ToDuration();
        return den % played.Denominator == 0 ? (played.Numerator * den / played.Denominator, den) : (played.Numerator, played.Denominator);
    }

    private static IReadOnlyList<int> ReadTuning(XElement track) =>
        track.Descendants("Property").FirstOrDefault(p => p.Attribute("name")?.Value == "Tuning")?.Element("Pitches")?.Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList() ?? [];

    internal static (int, int) ParseTime(string? time)
    {
        var parts = time?.Split('/');
        return parts is { Length: 2 } && int.TryParse(parts[0], out var n) && int.TryParse(parts[1], out var d) && n > 0 && d > 0
            ? (n, d) : (4, 4);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
