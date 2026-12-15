# Neck artwork (fretboard.png)

The fretboard is drawn in three layers: **neck picture → strings → dots**. Strings, dots and clicks are placed
by one set of numbers — `NeckGeometry` — measured on the picture, so they always line up with it.

## Current picture

`branding/fretboard.png` — 2172 × 254 px, 24 frets, no strings, cropped to the neck
(transparent around it). Its measurements are in `src/Everpoint.App/Controls/NeckArtwork.cs`:

- `FretLines` — x of the nut and each of the 24 fret wires, as a fraction of the picture width;
- `TopAtNut / TopAtEnd / BottomAtNut / BottomAtEnd` — the neck's edges at both ends (it widens towards the body),
  strings are spread between them, so they fan out exactly like on the photo;
- `StringInset` — gap from the outer strings to the edge;
- `VerticalStretch = 1.0` — shown in its own proportions (no stretching).

The app carries a lighter copy, `src/Everpoint.App/Assets/fretboard.webp` (five times smaller, which the web version
needs), made with `cwebp -q 92 -m 6 branding/fretboard.png -o src/Everpoint.App/Assets/fretboard.webp`.

## Showing fewer frets

The ⚙ menu (top right) has a slider from 15 to 24 frets. The same picture is cropped a little after the last
visible fret and enlarged to the full width (`FretboardView.VisibleFrets`), so no extra pictures are needed.

## Replacing the picture

1. Crop the new neck tightly (left edge just before the nut, right edge right after the last fret, low E at the bottom),
   transparent or dark background, **no strings**. Save it as `branding/fretboard.png`.
2. Measure it:

   ```bash
   python3 tools/measure_neck.py branding/fretboard.png /tmp/neck.json
   ```

   The script (pure Python) finds the neck edges and the bright fret wires and prints the numbers.
3. Paste them into `NeckArtwork.cs`. If the number of frets changes, also change `new Fretboard(fretCount: …)`
   in `MainViewModel`.

Without the picture the app draws a dark neck with real-guitar fret spacing (`NeckGeometry.Procedural`).
