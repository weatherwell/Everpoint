using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Everpoint.Core.Import;
using Everpoint.Core.Model;

namespace Everpoint.Core.Export;

/// <summary>
/// Writes Guitar Pro 7/8 files (.gp), the same format <see cref="GuitarProFile"/> reads.
/// A phrase of your own becomes a new one-track score. An imported song starts from its own file: the other tracks,
/// the layout and every untouched bar stay as they were, only the bars that were changed are written anew.
/// </summary>
public static class GuitarProExport
{
    private const string ScoreEntry = "Content/score.gpif";

    /// <summary>A phrase as a score of its own: one guitar track.</summary>
    /// <param name="program">The General MIDI program of the guitar's tone.</param>
    public static byte[] FromPhrase(Phrase phrase, string title, Tuning tuning, int program)
    {
        var score = new Score(NewScore(title, tuning, program));
        var bars = phrase.Bars is { Count: > 0 } own
            ? own.ToList()
            : Enumerable.Repeat(new PhraseBar(phrase.BeatsPerBar, 4), Math.Max(1, phrase.BarCount)).ToList();
        for (var i = 0; i < bars.Count; i++)
        {
            score.AddMasterBar(bars[i]);
            if (i == 0 || Math.Abs(bars[i].TempoScale - bars[i - 1].TempoScale) > 1e-9)
                score.AddTempo(i, phrase.Tempo * bars[i].TempoScale);
        }
        var cells = Cells(phrase.Steps);
        AddBarsUntil(score, bars, End(cells));
        var start = Fraction.Zero;
        for (var i = 0; i < bars.Count; i++)
        {
            var end = start + Length(bars[i]);
            score.SetBar(i, 0, Pieces(cells, start, end), phrase, 0);
            start = end;
        }
        return Pack(score.Finish(), new Dictionary<string, byte[]>());
    }

    /// <summary>An imported song with one of its tracks as it is now in the editor.</summary>
    /// <param name="phrase">The track's phrase, edited or not, at the tempo to write.</param>
    /// <param name="tuning">The tuning its frets are for.</param>
    public static byte[] FromSong(GuitarProFile song, int track, Phrase phrase, Tuning tuning)
    {
        var score = new Score(new XElement(song.Root));
        var faster = phrase.Tempo == song.PhraseTempo ? 1 : phrase.Tempo / (double)song.Tempo;
        if (faster != 1) score.ScaleTempo(faster, phrase.Tempo);
        var retuned = !song.Tracks[track].Tuning.SequenceEqual(tuning.OpenStringsMidi);
        if (retuned) score.SetTuning(track, tuning);

        var played = song.ReadBars(track);
        var original = Cells(new Phrase(played.SelectMany(b => b.Steps.Select(s => s.Step)).ToList()).Steps, // as the editor got them
            played.SelectMany(b => b.Steps.Select(s => s.BeatIds)).ToList());
        var cells = Cells(phrase.Steps);
        if (!retuned && Same(original, cells)) return Pack(score.Finish(), song.OtherFiles); // not a note changed

        // what each bar holds now: null = exactly what it held before
        var bars = played.Select(b => b.Bar).ToList();
        var contents = new List<List<Piece>?>();
        var at = cells.Select((c, i) => (c.Start, i)).ToDictionary(c => c.Start, c => c.i);
        var originalAt = original.ToDictionary(c => c.Start);
        var (start, first) = (Fraction.Zero, 0);
        foreach (var bar in played)
        {
            var end = start + Length(bar.Bar);
            var count = bar.Steps.Count;
            var untouched = !retuned && count > 0 && original[first].Start == start && at.TryGetValue(start, out var now)
                            && now + count <= cells.Count
                            && Same(original.GetRange(first, count), cells.GetRange(now, count))
                            && original[first + count - 1].End == end;
            contents.Add(untouched ? null : Pieces(cells, start, end, retuned ? null : originalAt));
            first += count;
            start = end;
        }

        // Repeats stay repeats as long as every time through is the same; otherwise the song is written out in full.
        var order = played.Select(b => b.Index).ToList();
        var passes = order.Select((bar, i) => (bar, i)).ToLookup(p => p.bar, p => p.i);
        var written = order.Distinct().Count() != order.Count
                      && passes.Any(p => p.Select(i => Key(contents[i])).Distinct().Count() > 1);
        if (written) score.WriteOut(order, song.TempoAtBar, faster);

        for (var i = 0; i < contents.Count; i++)
        {
            if (contents[i] is not { } pieces || (!written && passes[order[i]].First() != i)) continue;
            score.SetBar(written ? i : order[i], track, pieces, phrase, retuned ? null : score.Voice(written ? i : order[i], track));
        }

        // the phrase grew longer than the song: more bars at its end, silent on the other tracks
        var added = bars.Count;
        var from = start;
        AddBarsUntil(score, bars, End(cells));
        var index = score.BarCount - (bars.Count - added);
        for (var i = added; i < bars.Count; i++, index++)
        {
            var end = from + Length(bars[i]);
            score.SetBar(index, track, Pieces(cells, from, end), phrase, null);
            from = end;
        }
        return Pack(score.Finish(), song.OtherFiles);
    }

    // ---- Steps on the timeline, and how each leads into the next ----

    /// <summary>What joins a note to the next one on its string.</summary>
    private readonly record struct Link(int Slide, bool Hopo);

    private sealed class Cell(PhraseStep step, Fraction start, bool tiedOn, IReadOnlyList<string>? beatIds)
    {
        public PhraseStep Step { get; } = step;
        public Fraction Start { get; } = start;
        public Fraction End { get; } = start + step.Duration;
        public bool TiedOn { get; } = tiedOn;

        /// <summary>The beats of the file this step was read from.</summary>
        public IReadOnlyList<string>? BeatIds { get; } = beatIds;

        /// <summary>Per string: the note slides or is hammered on into the next one there.</summary>
        public SortedDictionary<int, Link> Out { get; } = [];

        /// <summary>Strings whose note is reached by a slide from the note before (so it needs no slide of its own).</summary>
        public HashSet<int> SlidInto { get; } = [];

        private string? _key;

        /// <summary>Two steps with the same key are written the same way.</summary>
        public string Key => _key ??= string.Join('|', Step.Duration, Step.Tied, TiedOn,
            string.Join(',', Step.Notes.Select(n => n with { Technique = null })),
            string.Join(',', Step.Notes.Select(n => n.Technique is { } t ? $"{t.BendSemitones} {t.Release} {t.Vibrato} {string.Join(',', t.Curve ?? [])}" : "")),
            string.Join(',', Out), string.Join(',', SlidInto));
    }

    private static List<Cell> Cells(IReadOnlyList<PhraseStep> steps, IReadOnlyList<IReadOnlyList<string>>? beatIds = null)
    {
        var cells = new List<Cell>(steps.Count);
        var last = new Dictionary<int, (Cell Cell, int Midi)>(); // string → its latest note
        var at = Fraction.Zero;
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var cell = new Cell(step, at, i + 1 < steps.Count && steps[i + 1].Tied, beatIds?[i]);
            foreach (var note in step.Notes)
            {
                if (!step.Tied && note.Style is { } style && last.TryGetValue(note.StringIndex, out var before))
                {
                    // ±3 with another pitch before it: a slide in from nowhere. Anything else came from the note before,
                    // even if that one was changed since.
                    var slides = style.SlideFrom != 0 && before.Midi != note.Midi;
                    if (slides && (style.Legato || Math.Abs(style.SlideFrom) != 3 || Math.Abs(before.Midi - note.Midi - style.SlideFrom) < 1e-9))
                    {
                        before.Cell.Out[note.StringIndex] = new Link(style.Legato ? 2 : 1, false);
                        cell.SlidInto.Add(note.StringIndex);
                    }
                    else if (style.Legato) before.Cell.Out[note.StringIndex] = new Link(0, true);
                }
                last[note.StringIndex] = (cell, note.Midi);
            }
            cells.Add(cell);
            at = cell.End;
        }
        return cells;
    }

    private static bool Same(List<Cell> a, List<Cell> b) => a.Count == b.Count && a.Zip(b).All(p => p.First.Key == p.Second.Key);

    private static Fraction End(List<Cell> cells) => cells.Count == 0 ? Fraction.Zero : cells[^1].End;

    private static Fraction Length(PhraseBar bar) => new(bar.Numerator, bar.Denominator);

    private static void AddBarsUntil(Score score, List<PhraseBar> bars, Fraction end)
    {
        var length = bars.Aggregate(Fraction.Zero, (sum, b) => sum + Length(b));
        while (length < end)
        {
            var bar = bars[^1] with { Section = null };
            bars.Add(bar);
            score.AddMasterBar(bar);
            length += Length(bar);
        }
    }

    // ---- A bar's contents ----

    /// <summary>A step or the part of it inside one bar (Cell null = silence); First/Last: holds the step's start/end.</summary>
    private sealed record Piece(Cell? Cell, Fraction Length, bool First, bool Last, Cell? Original);

    private static List<Piece> Pieces(List<Cell> cells, Fraction start, Fraction end, Dictionary<Fraction, Cell>? originalAt = null)
    {
        var pieces = new List<Piece>();
        var at = start;
        var low = 0;
        var high = cells.Count;
        while (low < high) // the first step that ends after the bar line
        {
            var middle = (low + high) / 2;
            if (cells[middle].End <= start) low = middle + 1; else high = middle;
        }
        for (var i = low; i < cells.Count && cells[i].Start < end; i++)
        {
            var cell = cells[i];
            var to = Fraction.Min(cell.End, end);
            pieces.Add(new Piece(cell, to - at, cell.Start >= start, cell.End <= end, originalAt?.GetValueOrDefault(cell.Start)));
            at = to;
        }
        if (at < end) pieces.Add(new Piece(null, end - at, true, true, null));
        return pieces;
    }

    private static string Key(List<Piece>? pieces) =>
        pieces is null ? "same" : string.Join('\n', pieces.Select(p => $"{p.Cell?.Key} {p.Length.Numerator}/{p.Length.Denominator} {p.First} {p.Last}"));

    // ---- The score: tables that point at each other by id ----

    private sealed class Score
    {
        private readonly XElement _root, _masterBars, _bars, _voices, _beats, _notes, _rhythms;
        private readonly Dictionary<string, XElement> _barById, _voiceById, _beatById;
        private readonly Dictionary<(string, int, int, int), string> _rhythmIds = [];
        private readonly Dictionary<XElement, int> _nextId = [];
        private readonly int _tracks;

        public Score(XElement root)
        {
            _root = root;
            _masterBars = Table("MasterBars");
            _bars = Table("Bars");
            _voices = Table("Voices");
            _beats = Table("Beats");
            _notes = Table("Notes");
            _rhythms = Table("Rhythms");
            _barById = ById(_bars);
            _voiceById = ById(_voices);
            _beatById = ById(_beats);
            _tracks = Tracks.Count;
            foreach (var r in _rhythms.Elements("Rhythm"))
                if (r.Attribute("id") is { } id && r.Elements().All(e => e.Name.LocalName is "NoteValue" or "AugmentationDot" or "PrimaryTuplet"))
                    _rhythmIds.TryAdd((r.Element("NoteValue")?.Value ?? "", Number(r.Element("AugmentationDot"), "count", 0),
                        Number(r.Element("PrimaryTuplet"), "num", 1), Number(r.Element("PrimaryTuplet"), "den", 1)), id.Value);
        }

        public int BarCount => _masterBars.Elements("MasterBar").Count();

        private List<XElement> Tracks => _root.Element("Tracks")?.Elements("Track").ToList() ?? [];

        private XElement Table(string name)
        {
            if (_root.Element(name) is { } table) return table;
            var made = new XElement(name);
            _root.Add(made);
            return made;
        }

        private static Dictionary<string, XElement> ById(XElement table)
        {
            var result = new Dictionary<string, XElement>();
            foreach (var e in table.Elements()) if (e.Attribute("id") is { } id) result.TryAdd(id.Value, e);
            return result;
        }

        private static int Number(XElement? e, string attribute, int otherwise) =>
            int.TryParse(e?.Attribute(attribute)?.Value, out var n) ? n : otherwise;

        /// <summary>Puts an element into a table under the next free id.</summary>
        private string Add(XElement table, XElement element)
        {
            if (!_nextId.TryGetValue(table, out var next))
                next = table.Elements().Select(e => Number(e, "id", -1)).DefaultIfEmpty(-1).Max() + 1;
            _nextId[table] = next + 1;
            var id = next.ToString(CultureInfo.InvariantCulture);
            element.SetAttributeValue("id", id);
            table.Add(element);
            if (table == _bars) _barById[id] = element;
            else if (table == _voices) _voiceById[id] = element;
            else if (table == _beats) _beatById[id] = element;
            return id;
        }

        // ---- Bars ----

        /// <summary>A bar at the end; tracks that are in the score already get silence in it.</summary>
        public void AddMasterBar(PhraseBar bar)
        {
            var before = _masterBars.Elements("MasterBar").LastOrDefault();
            var beforeIds = GuitarProFile.Ids(before?.Element("Bars")?.Value);
            var ids = new List<string>();
            for (var t = 0; t < _tracks; t++)
            {
                var clef = t < beforeIds.Count && _barById.TryGetValue(beforeIds[t], out var b) ? b.Element("Clef")?.Value : null;
                var voice = NewVoice(Silence(Length(bar)));
                ids.Add(Add(_bars, new XElement("Bar", new XElement("Clef", clef ?? "G2"), new XElement("Voices", $"{voice} -1 -1 -1"))));
            }
            _masterBars.Add(new XElement("MasterBar",
                before?.Element("Key") is { } key ? new XElement(key) : new XElement("Key",
                    new XElement("AccidentalCount", 0), new XElement("Mode", "Major"), new XElement("TransposeAs", "Sharps")),
                new XElement("Time", bar.ToString()),
                new XElement("Bars", string.Join(' ', ids)),
                bar.Section is null ? null : new XElement("Section", new XElement("Letter", new XCData("")), new XElement("Text", new XCData(Safe(bar.Section))))));
        }

        /// <summary>The voice of a track's bar that is played: the first one it has.</summary>
        public int? Voice(int bar, int track)
        {
            var ids = GuitarProFile.Ids(_masterBars.Elements("MasterBar").ElementAt(bar).Element("Bars")?.Value);
            if (track >= ids.Count || !_barById.TryGetValue(ids[track], out var e)) return null;
            var at = GuitarProFile.Ids(e.Element("Voices")?.Value).FindIndex(v => v != "-1");
            return at < 0 ? null : at;
        }

        /// <summary>Puts new contents into a track's bar. Its other voices stay, unless <paramref name="voice"/> is null.</summary>
        public void SetBar(int bar, int track, List<Piece> pieces, Phrase phrase, int? voice)
        {
            UseTrack(track);
            var ids = _masterBars.Elements("MasterBar").ElementAt(bar).Element("Bars")!;
            var list = GuitarProFile.Ids(ids.Value);
            while (list.Count <= track) list.Add("-1");
            // a copy: the file may use one bar in several places
            var made = _barById.TryGetValue(list[track], out var old) ? new XElement(old) : new XElement("Bar", new XElement("Clef", "G2"));
            made.Element("SimileMark")?.Remove(); // "the same as the bar before" isn't true any more
            var voices = voice is null ? [] : GuitarProFile.Ids(made.Element("Voices")?.Value);
            while (voices.Count < 4) voices.Add("-1");
            voices[voice ?? 0] = NewVoice(pieces.SelectMany(p => Beats(p, phrase)).ToList());
            made.SetElementValue("Voices", string.Join(' ', voices));
            list[track] = Add(_bars, made);
            ids.Value = string.Join(' ', list);
        }

        private string NewVoice(List<string> beats) => Add(_voices, new XElement("Voice", new XElement("Beats", string.Join(' ', beats))));

        /// <summary>Writes the repeats out: the bars in the order they are played, each time through with bars of its own.</summary>
        public void WriteOut(IReadOnlyList<int> order, Func<int, double> tempoAt, double tempoRatio)
        {
            var bars = _masterBars.Elements("MasterBar").ToList();
            _masterBars.RemoveNodes();
            var used = new HashSet<int>();
            foreach (var index in order)
            {
                var bar = new XElement(bars[index]);
                foreach (var jump in new[] { "Repeat", "AlternateEndings", "Directions" }) bar.Element(jump)?.Remove();
                if (!used.Add(index) && bar.Element("Bars") is { } ids)
                    ids.Value = string.Join(' ', GuitarProFile.Ids(ids.Value).Select(id => _barById.TryGetValue(id, out var b) ? Add(_bars, Copy(b)) : id));
                _masterBars.Add(bar);
            }
            // tempo, sound… changes sit at bar numbers: move them along, and say the tempo again where a jump changed it
            foreach (var list in _root.Descendants("Automations").ToList())
            {
                var byBar = list.Elements("Automation").ToLookup(a => int.TryParse(a.Element("Bar")?.Value, out var b) ? b : 0, a => new XElement(a));
                var isMaster = list.Parent?.Name.LocalName == "MasterTrack";
                list.RemoveNodes();
                double? tempo = null;
                for (var i = 0; i < order.Count; i++)
                {
                    var here = byBar[order[i]].Where(a => a.Element("Type")?.Value != "SyncPoint").Select(a => new XElement(a)).ToList();
                    foreach (var a in here) { a.SetElementValue("Bar", i); list.Add(a); }
                    if (!isMaster) continue;
                    var now = tempoAt(order[i]) * tempoRatio;
                    if (here.All(a => a.Element("Type")?.Value != "Tempo") && tempo is { } t && Math.Abs(t - now) > 1e-6) list.Add(Tempo(i, now));
                    tempo = now;
                }
            }
        }

        private XElement Copy(XElement bar)
        {
            var copy = new XElement(bar);
            copy.SetElementValue("Voices", string.Join(' ', GuitarProFile.Ids(bar.Element("Voices")?.Value)
                .Select(id => _voiceById.TryGetValue(id, out var v) ? Add(_voices, new XElement(v)) : id)));
            return copy;
        }

        // ---- Beats ----

        private List<string> Silence(Fraction length) => NoteValues(length).Select(v => Add(_beats, NewBeat(v, "MF"))).ToList();

        private XElement NewBeat((string Name, int Dots, int Num, int Den) value, string dynamic) => new("Beat",
            new XElement("Rhythm", new XAttribute("ref", Rhythm(value))),
            new XElement("Properties",
                Property("PrimaryPickupVolume", new XElement("Float", "0.500000")),
                Property("PrimaryPickupTone", new XElement("Float", "0.500000"))),
            new XElement("Dynamic", dynamic));

        private string Rhythm((string Name, int Dots, int Num, int Den) value)
        {
            if (_rhythmIds.TryGetValue(value, out var id)) return id;
            return _rhythmIds[value] = Add(_rhythms, new XElement("Rhythm", new XElement("NoteValue", value.Name),
                value.Dots == 0 ? null : new XElement("AugmentationDot", new XAttribute("count", value.Dots)),
                value.Num == 1 ? null : new XElement("PrimaryTuplet", new XAttribute("num", value.Num), new XAttribute("den", value.Den))));
        }

        /// <summary>The beats of one step (or a part of it): several when no single note value is that long.</summary>
        private List<string> Beats(Piece piece, Phrase phrase)
        {
            if (piece.Cell is not { Step.IsRest: false } cell)
                return piece is { Original.BeatIds.Count: > 0, First: true, Last: true } rest && rest.Original.Key == rest.Cell?.Key
                    ? [.. rest.Original.BeatIds]
                    : Silence(piece.Length);

            // a step that didn't change keeps its beat with all we know nothing about (fingering, dynamics, lyrics…)
            if (piece is { First: true, Last: true, Original.BeatIds.Count: > 0 } && piece.Original.Key == cell.Key) return [.. piece.Original.BeatIds];

            var before = piece is { First: true, Original.BeatIds: { Count: > 0 } ids } ? _beatById.GetValueOrDefault(ids[^1]) : null;
            var values = NoteValues(piece.Length);
            var result = new List<string>();
            for (var i = 0; i < values.Count; i++)
            {
                var (first, last) = (piece.First && i == 0, piece.Last && i == values.Count - 1);
                var beat = NewBeat(values[i], before?.Element("Dynamic")?.Value ?? "MF");
                if (i == 0) // words belong to the moment, not to the notes
                    foreach (var name in new[] { "FreeText", "Lyrics" })
                        if (before?.Element(name) is { } words) beat.Add(new XElement(words));
                beat.Add(new XElement("Notes", string.Join(' ', cell.Step.Notes.Select(n =>
                    Add(_notes, NewNote(n, cell, phrase, tiedIn: cell.Step.Tied || !first, tiedOn: cell.TiedOn || !last, first, last))))));
                result.Add(Add(_beats, beat));
            }
            return result;
        }

        // ---- Notes ----

        private int _transpose;

        private XElement NewNote(VoicingNote note, Cell cell, Phrase phrase, bool tiedIn, bool tiedOn, bool first, bool last)
        {
            var style = note.Style ?? new NoteStyle();
            var properties = new XElement("Properties",
                Property("ConcertPitch", Pitch(note.Midi)),
                Property("Fret", new XElement("Fret", note.Fret)),
                Property("String", new XElement("String", note.StringIndex)),
                Property("TransposedPitch", Pitch(note.Midi - _transpose)),
                Property("Midi", new XElement("Number", note.Midi)));
            void On(string name) => properties.Add(Property(name, new XElement("Enable")));

            var link = cell.Out.GetValueOrDefault(note.StringIndex);
            var slide = last ? link.Slide : 0;
            if (style.PalmMute) On("PalmMuted");
            if (style.Dead) On("Muted");
            if (last && link.Hopo) On("HopoOrigin");
            var struck = first && !cell.Step.Tied;
            if (struck)
            {
                var slidInto = cell.SlidInto.Contains(note.StringIndex);
                if (style.Legato && !slidInto) On("HopoDestination");
                if (style.SlideFrom != 0 && !slidInto) slide |= style.SlideFrom < 0 ? 16 : 32; // in from below / from above
                if (Harmonic(style.HarmonicShift, note.Fret) is var (type, touch))
                {
                    On("Harmonic");
                    properties.Add(Property("HarmonicType", new XElement("HType", type)));
                    properties.Add(Property("HarmonicFret", new XElement("HFret", Decimal(touch))));
                }
                if (note.Technique is { MaxBend: > 0 } technique)
                {
                    On("Bended");
                    var seconds = phrase.SecondsAt(cell.End.Value) - phrase.SecondsAt(cell.Start.Value);
                    foreach (var (name, value) in Bend(technique, seconds)) properties.Add(Property(name, new XElement("Float", Decimal(value))));
                }
            }
            if (last && !cell.TiedOn && style.SlideOut != 0) slide |= style.SlideOut < 0 ? 4 : 8; // out downwards / upwards
            if (slide != 0) properties.Add(Property("Slide", new XElement("Flags", slide)));

            var accent = !struck ? 0 : (style.Staccato ? 1 : 0) | (style.Accent > 0 ? 8 : 0);
            return new XElement("Note",
                new XElement("InstrumentArticulation", 0),
                properties,
                tiedIn || tiedOn ? new XElement("Tie", new XAttribute("origin", tiedOn), new XAttribute("destination", tiedIn)) : null,
                struck && style.Accent < 0 ? new XElement("AntiAccent", "Normal") : null,
                struck && note.Technique is { Vibrato: true } ? new XElement("Vibrato", "Slight") : null,
                style.LetRing ? new XElement("LetRing") : null,
                accent == 0 ? null : new XElement("Accent", accent));
        }

        /// <summary>The written pitch of a track is off by this many semitones (a guitar is written an octave higher).</summary>
        private void UseTrack(int track)
        {
            var transpose = Tracks[track].Element("Transpose");
            _transpose = (int.TryParse(transpose?.Element("Chromatic")?.Value, out var c) ? c : 0)
                         + 12 * (int.TryParse(transpose?.Element("Octave")?.Value, out var o) ? o : 0);
        }

        private static XElement Pitch(int midi)
        {
            var name = Letters[NoteNames.Mod12(midi)];
            return new XElement("Pitch", new XElement("Step", name[..1]), new XElement("Accidental", name[1..]),
                new XElement("Octave", (int)Math.Floor(midi / 12.0)));
        }

        private static readonly string[] Letters = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

        // ---- Tempo, tuning ----

        private XElement Automations
        {
            get
            {
                var master = Table("MasterTrack");
                if (master.Element("Automations") is { } list) return list;
                var made = new XElement("Automations");
                master.Add(made);
                return made;
            }
        }

        private static XElement Tempo(int bar, double bpm) => new("Automation",
            new XElement("Type", "Tempo"), new XElement("Linear", false), new XElement("Bar", bar), new XElement("Position", 0),
            new XElement("Visible", true), new XElement("Value", $"{Decimal(bpm)} 2"));

        public void AddTempo(int bar, double bpm) => Automations.Add(Tempo(bar, bpm));

        /// <summary>Another tempo for the whole song; its changes keep their proportions.</summary>
        public void ScaleTempo(double ratio, double first)
        {
            var changes = Automations.Elements("Automation").Where(a => a.Element("Type")?.Value == "Tempo").ToList();
            foreach (var value in changes.Select(a => a.Element("Value")))
            {
                var parts = value?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
                if (parts.Length > 0 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var bpm))
                    value!.Value = string.Join(' ', parts.Skip(1).Prepend(Decimal(bpm * ratio)));
            }
            if (changes.Count == 0) AddTempo(0, first);
        }

        public void SetTuning(int track, Tuning tuning)
        {
            var property = Tracks[track].Descendants("Property").FirstOrDefault(p => p.Attribute("name")?.Value == "Tuning");
            property?.SetElementValue("Pitches", string.Join(' ', tuning.OpenStringsMidi));
        }

        /// <summary>Drops what nothing points at any more.</summary>
        public XElement Finish()
        {
            Prune(_bars, _masterBars.Elements("MasterBar").Elements("Bars"));
            Prune(_voices, _bars.Elements("Bar").Elements("Voices"));
            Prune(_beats, _voices.Elements("Voice").Elements("Beats"));
            Prune(_notes, _beats.Elements("Beat").Elements("Notes"));
            return _root;
        }

        private static void Prune(XElement table, IEnumerable<XElement> references)
        {
            var used = references.SelectMany(r => GuitarProFile.Ids(r.Value)).ToHashSet();
            foreach (var e in table.Elements().Where(e => e.Attribute("id") is { } id && !used.Contains(id.Value)).ToList()) e.Remove();
        }
    }

    // ---- How things are said in the file ----

    private static XElement Property(string name, XElement value) => new("Property", new XAttribute("name", name), value);

    private static string Decimal(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    private static readonly string[] ValueNames = ["Whole", "Half", "Quarter", "Eighth", "16th", "32nd", "64th", "128th"];

    /// <summary>A length as written note values, longest first: plain, dotted, double-dotted, or in a tuplet (n in the time of m).</summary>
    internal static List<(string Name, int Dots, int Num, int Den)> NoteValues(Fraction length)
    {
        // an odd part of the denominator is a tuplet: 1/12 = an eighth of a triplet (3 in the time of 2)
        var num = length.Denominator;
        while (num % 2 == 0) num /= 2;
        if (num > 13) { num = 1; length = new Fraction(Math.Max(1, (long)Math.Round(length.Value * 128)), 128); } // no such tuplet: the nearest length
        var den = 1L;
        while (den * 2 < num) den *= 2;
        var left = new Fraction(length.Numerator * num, length.Denominator * den); // as written, without the tuplet
        var result = new List<(string, int, int, int)>();
        while (left > Fraction.Zero)
        {
            var found = false;
            for (var i = 0; i < ValueNames.Length && !found; i++)
                for (var dots = 2; dots >= 0 && !found; dots--)
                {
                    if (i + dots >= ValueNames.Length) continue;
                    var value = new Fraction((2L << dots) - 1, 1L << (i + dots)); // 1, 3/2, 7/4 of 1/2^i
                    if (value > left) continue;
                    result.Add((ValueNames[i], dots, (int)num, (int)den));
                    left -= value;
                    found = true;
                }
            if (!found) break; // shorter than a 128th
        }
        if (result.Count == 0) result.Add((ValueNames[^1], 0, (int)num, (int)den));
        return result;
    }

    /// <summary>Where a string is touched for its harmonics, n = 2…8, and how far above the open string they sound.</summary>
    private static readonly (double Touch, int Above)[] HarmonicPoints = [(12, 12), (7, 19), (5, 24), (4, 28), (3.2, 31), (2.7, 34), (2.4, 36)];

    private static (string Type, double Touch)? Harmonic(int shift, int fret)
    {
        if (shift == 0) return null;
        foreach (var (touch, above) in HarmonicPoints)
            if (above - fret == shift && Math.Abs(touch - fret) < 0.7) return ("natural", touch);
        foreach (var (touch, above) in HarmonicPoints)
            if (above == shift) return ("artificial", touch);
        return null;
    }

    /// <summary>A bend as the file's three points: offsets in % of the note, heights in % of a whole tone.</summary>
    private static IEnumerable<(string Name, double Value)> Bend(Articulation technique, double seconds)
    {
        IReadOnlyList<BendPoint> curve;
        if (technique.Curve is { Count: > 0 } own) curve = own;
        else
        {
            var up = Math.Clamp(Math.Round((Articulation.BendStart + Articulation.BendTime) / Math.Max(seconds, 0.05), 2), 0.1, 0.5);
            double top = technique.BendSemitones;
            curve = technique.Release
                ? [new(0, 0), new(up, top), new(0.6, top), new(Math.Min(1, 0.6 + up), 0)]
                : [new(0, 0), new(up, top)];
        }
        yield return ("BendOriginOffset", curve[0].Position * 100);
        yield return ("BendOriginValue", curve[0].Semitones * 50);
        if (curve.Count > 2)
        {
            yield return ("BendMiddleOffset1", curve[1].Position * 100);
            if (curve.Count > 3) yield return ("BendMiddleOffset2", curve[^2].Position * 100);
            yield return ("BendMiddleValue", curve[1].Semitones * 50);
        }
        yield return ("BendDestinationOffset", curve[^1].Position * 100);
        yield return ("BendDestinationValue", curve[^1].Semitones * 50);
    }

    // ---- A new score ----

    private static XElement NewScore(string title, Tuning tuning, int program)
    {
        var (name, type, icon, path) = program switch
        {
            24 => ("Nylon Guitar", "nylonGuitar", 1, "Stringed/Acoustic Guitars/Nylon Guitar"),
            25 => ("Acoustic Guitar (steel)", "steelGuitar", 22, "Stringed/Acoustic Guitars/Steel Guitar"),
            29 => ("Overdriven Guitar", "electricGuitar", 4, "Stringed/Electric Guitars/Overdrive Guitar"),
            _ => ("Electric Guitar (clean)", "electricGuitar", 3, "Stringed/Electric Guitars/Clean Guitar"),
        };
        if (path.EndsWith("Clean Guitar")) program = 27;
        static XElement Text(string element, string text) => new(element, new XCData(Safe(text)));
        static XElement Named(string property, params object[] value) => new("Property", new XAttribute("name", property), value);
        return new XElement("GPIF",
            new XElement("GPVersion", "8.1.3"),
            new XElement("GPRevision", new XAttribute("required", 12024), new XAttribute("recommended", 13000), 13007),
            new XElement("Encoding", new XElement("EncodingDescription", "GP8")),
            new XElement("Score", Text("Title", title),
                new[] { "SubTitle", "Artist", "Album", "Words", "Music", "WordsAndMusic", "Copyright", "Tabber", "Instructions", "Notices" }.Select(e => Text(e, "")),
                new XElement("ScoreSystemsDefaultLayout", 4), new XElement("ScoreSystemsLayout", 4),
                new XElement("ScoreZoomPolicy", "Value"), new XElement("ScoreZoom", 1), new XElement("MultiVoice", 0)),
            new XElement("MasterTrack", new XElement("Tracks", 0), new XElement("Automations")),
            new XElement("Tracks", new XElement("Track", new XAttribute("id", 0),
                Text("Name", "Guitar"), Text("ShortName", "guit."), new XElement("Color", "235 152 125"),
                new XElement("SystemsDefautLayout", 3), new XElement("SystemsLayout", 1), // "Defaut": that is how the format spells it
                new XElement("PalmMute", 0), new XElement("PlayingStyle", "Default"), new XElement("UseOneChannelPerString"), new XElement("IconId", icon),
                new XElement("InstrumentSet", new XElement("Name", name), new XElement("Type", type), new XElement("LineCount", 5),
                    new XElement("Elements", new XElement("Element", new XElement("Name", "Pitched"), new XElement("Type", "pitched"), new XElement("SoundbankName"),
                        new XElement("Articulations", new XElement("Articulation", new XElement("Name"), new XElement("StaffLine", 0),
                            new XElement("Noteheads", "noteheadBlack noteheadHalf noteheadWhole"), new XElement("TechniquePlacement", "outside"),
                            new XElement("TechniqueSymbol"), new XElement("InputMidiNumbers"), new XElement("OutputRSESound"), new XElement("OutputMidiNumber", 0)))))),
                new XElement("Transpose", new XElement("Chromatic", 0), new XElement("Octave", -1)),
                new XElement("ForcedSound", -1),
                new XElement("Sounds", new XElement("Sound", Text("Name", name), Text("Label", name), new XElement("Path", path), new XElement("Role", "User"),
                    new XElement("MIDI", new XElement("LSB", 0), new XElement("MSB", 0), new XElement("Program", program)))),
                new XElement("MidiConnection", new XElement("Port", 0), new XElement("PrimaryChannel", 0), new XElement("SecondaryChannel", 1),
                    new XElement("ForeOneChannelPerString", false)),
                new XElement("PlaybackState", "Default"), new XElement("AudioEngineState", "RSE"),
                new XElement("Staves", new XElement("Staff", new XElement("Properties",
                    Named("CapoFret", new XElement("Fret", 0)), Named("FretCount", new XElement("Number", 24)),
                    Named("PartialCapoFret", new XElement("Fret", 0)), Named("PartialCapoStringFlags", new XElement("Bitset", "000000")),
                    Named("Tuning", new XElement("Pitches", string.Join(' ', tuning.OpenStringsMidi)), new XElement("Instrument", "Guitar"),
                        Text("Label", ""), new XElement("LabelVisible", true)),
                    new[] { "ChordCollection", "ChordWorkingSet", "DiagramCollection", "DiagramWorkingSet" }.Select(p => Named(p, new XElement("Items"))),
                    Text("Name", "Standard")))))),
            new[] { "MasterBars", "Bars", "Voices", "Beats", "Notes", "Rhythms" }.Select(e => new XElement(e)));
    }

    /// <summary>Without characters XML can't hold.</summary>
    private static string Safe(string text) => new(text.Where(System.Xml.XmlConvert.IsXmlChar).ToArray());

    private static byte[] Pack(XElement score, IReadOnlyDictionary<string, byte[]> others)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var stream = zip.CreateEntry(ScoreEntry).Open())
            using (var writer = System.Xml.XmlWriter.Create(stream, new System.Xml.XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
                new XDocument(new XDeclaration("1.0", "utf-8", null), score).Save(writer);
            foreach (var (name, contents) in others.ContainsKey("VERSION") ? others : new Dictionary<string, byte[]>(others) { ["VERSION"] = "7.0"u8.ToArray() })
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(contents);
            }
        }
        return ms.ToArray();
    }
}
