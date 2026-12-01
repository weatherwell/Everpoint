# Testing

Automated tests live in `tests/Everpoint.Tests` (xUnit) and cover the `Everpoint.Core` library and the
app's view models (no window needed). Run them with:

```bash
dotnet test Everpoint.slnx
```

Latest run: **251 tests, 251 passed** — full log in [`test-run.txt`](test-run.txt).

| Test class | What it checks | Tests |
|---|---|---|
| `SpecTableTests` | rows T01–T20 of the table below, one test per row | 21 |
| `NoteTests`, `IntervalTests`, `ChordTests`, `ScaleTests` | each element type: names, notes, degrees, errors, playback | 47 |
| `PolymorphismTests` | one list of `MusicElement`, four behaviours; `Transpose` overloads | 7 |
| `FretboardTests` | notes on the neck, boundaries, positions with degrees | 13 |
| `JsonElementRepositoryTests` | save / load / delete, `$type` tag, corrupted file | 8 |
| `WaveRendererTests` | WAV header, timing of chord vs scale, no clipping | 5 |
| `LoggerTests` | line format, levels, never throws | 2 |
| `ShapeTests` | isolated shapes: G major 3NPS pattern 1, A minor pentatonic box 1, blues box, chord area around a root | 8 |
| `VoicingTests` | voicings: open-chord names (Am, G, C/E, Cmaj7…), toggling notes, exact positions, strum, sliding, barre shapes from chord shapes, library | 17 |
| `PhraseTests` | durations as exact fractions, milliseconds at a tempo, triplets, ties, 3/4, notes/chords/rests in time, bars, editing, transposing, library | 17 |
| `InstrumentTests` | four tones play without clipping; nylon darker than steel; electric sustains longer; overdrive compressed | 8 |
| `ArticulationTests` | bend curves (½, full, release), one-sided vibrato (3 pushes up, back to the note; eased off on a bend), a bent note really sounds a tone higher (autocorrelation), techniques saved | 7 |
| `GuitarProTests` | Guitar Pro 7/8 import on a hand-written score: tracks, tuning, tempo, bars 4/4–3/4–6/8, sections, dotted/double-dotted/triplet rhythms, grace notes, bend curves, vibrato, ties, palm mute, zip archive, bad files | 5 |
| `PlayingStyleTests` | let ring vs damped notes, one note per string, staccato, palm mute, dead notes, accents/ghosts, ties keep sounding; Guitar Pro styles (slides, hammer-ons, harmonics, accents) | 7 |
| `TuningTests` | presets, custom tuning by semitones per string, positions follow the tuning, retuning keeps pitch, impossible notes refused | 6 |
| `PlaybackTests` | with a fake sound service: start from the selected step, seek by click, pause/resume, tone / speed / loop changes carry on from the same place (paused stays paused), retuning moves frets and refuses a low D in standard, step styles, ties, clear/edit stops a paused phrase, upcoming-note preview (auto hides it in fast runs) | 15 |
| `MetronomeAndColourTests` | click track timing, tempo limits, even (unaccented) clicks, degree → colour role | 15 |
| `MainViewModelTests` | UI logic: root buttons, fret click per mode, build-from-note menu, chips, save, open from library, colours, tempo, isolated shapes, voicings, phrases, triplets/ties/meter | 24 |

## Test table (for section 2.2 of the explanatory note)

Notes are numbered C = 0 … B = 11 (A = 9). String 0 is the thickest (low E).

| № | Type | Input | Expected | Actual |
|---|---|---|---|---|
| 1 | function | `new Note("A")` | Root = 9, Frequency = 440 Hz | ✅ matches |
| 2 | error | `new Note("H#")` | `InvalidNoteException` | ✅ matches |
| 3 | boundary | `new Note(12)`, `new Note(-1)` | `InvalidNoteException` | ✅ matches |
| 4 | function | `Chord(9, Minor)` | "Am", notes A, C, E | ✅ matches |
| 5 | function | Am + `AddExtension("7")` | "Am7", notes A, C, E, G | ✅ matches |
| 6 | error | Am7 + `AddExtension("maj7")` | `IncompatibleExtensionException`, chord stays Am7 | ✅ matches |
| 7 | error | Am7 + `AddExtension("7")` again | `IncompatibleExtensionException` (duplicate) | ✅ matches |
| 8 | function | `Scale(0, Major)` | 7 notes: C D E F G A B | ✅ matches |
| 9 | function | `Scale(4, MinorPentatonic)` | E G A B D, degrees 1 ♭3 4 5 ♭7 | ✅ matches |
| 10 | function | `Interval(9, 7)` | "A – perfect fifth", notes A, E | ✅ matches |
| 11 | boundary | `Interval(9, 0)`, `Interval(9, 13)` | `ArgumentOutOfRangeException` (size outside 1–12) | ✅ matches |
| 12 | function | Am7 `.Transpose(2)` | "Bm7" | ✅ matches |
| 13 | boundary | C `.Transpose(-1)`, C `.Transpose(-13)` | B (Root = 11) both times | ✅ matches |
| 14 | function | `GetNoteAt(0, 5)` | A (9) | ✅ matches |
| 15 | boundary | `GetNoteAt(0, 0)`, `(0, 12)`, `(5, 15)` | E, E, G | ✅ matches |
| 16 | error | `GetNoteAt(0, 16)`, `GetNoteAt(6, 0)` | `FretOutOfRangeException` | ✅ matches |
| 17 | function | `Chord(9, Minor).GetPositions(board)` | only A, C, E; every A labelled "1" | ✅ matches |
| 18 | function | save Am7 and a scale, read with a new repository | come back as `Chord` and `Scale`, same names | ✅ matches |
| 19 | error | corrupted `library.json` | `StorageException`, `library.bak.json` created, empty library, ERROR in log | ✅ matches |
| 20 | error | save with an empty title | Save button disabled (`CanSave = false`) | ✅ matches |
| 21 | UI (manual) | minimise the window | window hidden, icon in tray / menu bar | ⬜ check by hand |
| 22 | UI (manual) | tray menu "Open Everpoint"; "Exit" | window restored; app closed, icon gone | ⬜ check by hand |

## Problems found during development and how they were fixed

These are the real issues met while building the MVP (use them for table 2.4 of the note).

| Problem | Cause | Fix |
|---|---|---|
| WPF project builds on the Mac but can't run | WPF is Windows-only | UI moved to Avalonia (same XAML + MVVM approach, cross-platform) |
| `Strings` class missing when building from the terminal | the `.resx` code generator only runs inside Visual Studio | generate it with MSBuild (`StronglyTypedClassName` in the `.csproj`) |
| Loading the library threw `InvalidOperationException` | constructor parameter types didn't match the properties (`DateTime?` vs `DateTime`, `IEnumerable` vs `IReadOnlyList`), so `System.Text.Json` couldn't bind them | made the `[JsonConstructor]` parameters exactly match the properties |
| A hand-edited file could contain an impossible chord (7 + maj7) | deserialisation could bypass validation | extensions are loaded through `AddExtension`, so `Validate()` runs and the file is rejected (`StorageException`) |
| Unit tests wrote into the real `Logger.txt` | `Logger` is static with one default path | tests redirect the log to a temp file at start-up |
| One test failed now and then | two test classes changed the static log path in parallel | tests run sequentially (the suite still takes < 1 s) |

## Screenshots

| | |
|---|---|
| ![Chord](screenshots/main-chord.png) | ![Scale](screenshots/main-scale.png) |
| ![Interval](screenshots/main-interval.png) | ![Note](screenshots/main-note.png) |
| ![Library](screenshots/library.png) | ![Save](screenshots/save-dialog.png) |
