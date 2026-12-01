# Roadmap after the MVP

Ordered so that each step builds on the previous one.

## 1. Preparatory redesign — done
- Near-black background with a soft blue glow, translucent "glass" panels, sidebar like the reference.
- Fretboard split into layers: neck (ready for a real dark neck picture, see `fretboard-art.md`) → strings → glass dots.
- Strings are lines that can light up: clicking a fret lights the sounding length (from the fret to the bridge) and makes it vibrate.

## 2. Real neck picture
- Find or shoot a dark neck photo without strings, crop it to the rules in `fretboard-art.md`, measure fret positions if needed.

## 3. Note pop-up on the fretboard
- Clicking a dot opens a small glass pop-up: **Build interval / chord / scale** from this note.
- "Interval" shows the 11 intervals; hovering one shows its mood (Stanislav's own descriptions go into `Strings.resx`).
- Same idea for chords (types + extensions with moods) and scales.

## 3b. Isolated shapes — done
- "Isolate shape" switch: one shape instead of every note on the neck.
- Scales: seven 3NPS patterns (7-note scales), five boxes (pentatonics), blues boxes with the blue note.
- Chords / intervals: the notes in a four-fret window around the root on the 6th, 5th, 4th or 3rd string.
- Chord shapes turn into real voicings (one note per string) with "Edit as voicing".

## 4. Several notes at once (free constructions) — done
- Pick any notes on the neck (one per string), play them together or one after another.
- Light up all their sounding lengths while they ring.
- New `MusicElement` descendant (e.g. `Voicing` / `Construction`) that stores exact positions (string + fret),
  so the library saves real shapes, not only "root + type". Polymorphism keeps the rest of the app unchanged.

## 4b. Phrases (melodies with rhythm) — done (first version)
- Phrase mode: steps with durations (whole … sixteenth, dotted), notes or chords per step, rests.
- Tab strip under the neck: block width = duration, 4/4 bar lines, click a block to edit it.
- Plays at the metronome's tempo with a moving highlight on the neck; saved in the library.
- Triplets, ties and 3/4 added; metronome 4/4, 3/4 or even clicks.
- Low-latency in-process audio (OpenAL Soft): a few ms instead of ~150; phrase play/pause/resume and loop.
- Possible next: playing together with the metronome click, ASCII-tab export,
  bends/vibrato as marks on a step.

## 5. Playback effects
- Bends and vibrato drawn on the string lines (the string layer is already separate) and heard in the synth.
- Metronome.

## 5b. Tones — done
- Instrument hierarchy (Acoustic, Nylon, Clean electric, Overdrive), all synthesised: Karplus–Strong string
  with per-instrument pluck brightness, pick position, sustain, plus amp processing (drive, cabinet) on the mix.

## 5c. Bends and vibrato — done
- Articulation on a phrase step: bend ½ / full / 1½, release, vibrato.
- Sound: Karplus–Strong with a delay line that changes length while the string rings (fractional delay),
  so the pitch really glides; the fretboard draws the string pushed sideways from the fret and rocking.

## 5d. Guitar Pro import — done (first version)
- Open .gp (Guitar Pro 7/8): pick a six-string guitar track; notes, rests, chords, all rhythms (dots, double dots,
  tuplets, 32nds/64ths), ties, bend curves, vibrato, bars with their own time signatures and section names, tempo.
- Played like a guitar: one note per string, notes stop after their length unless let ring; palm mute, dead notes,
  staccato, hammer-ons/pull-offs, slides in/between notes, harmonics, accents and ghost notes all sound.
- Seek by clicking the tab strip, switch tracks while it plays, the neck takes the track's tuning.
- Not yet: repeats/alternate endings, tempo changes during the song, second voices, bass; 7-string and older formats (.gp5/.gpx) are low priority.

## 5e. Tunings — done
- Presets (Drop D, E♭, D, Drop C, Open G, Open D, DADGAD) and a custom tuning: each string ▲/▼ a semitone from standard.

## 6. Customisation
- Background gradient and dot colours editable, saved to JSON (settings file next to the library).

## Later (course project / website)
- Harmony helper: choose a key first, get chord suggestions with mood hints.
- Scale on one string with a chosen number of notes for fingering practice.
- Web version reusing `Everpoint.Core`.
