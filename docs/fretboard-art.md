# Neck artwork (fretboard.png)

The fretboard is drawn in three layers: **neck → strings → dots**. The neck layer can be replaced by a picture.

## How to plug in a picture

1. Save a dark fretboard image **without strings** as `src/Everpoint.App/Assets/fretboard.png`.
2. Rebuild. If the file exists, it is drawn instead of the procedural neck (`MainWindow.axaml.cs`, `NeckArt`).
   Frets and inlays are then *not* drawn — they come from the picture. Strings and dots are still drawn on top.

## What the picture must look like

- **Left edge = the nut**, **right edge = a little after the 15th fret** (about half a fret).
- Only the neck: crop off the headstock and body, no background around it.
- Horizontal, low E string side at the **bottom**.
- Height ≈ 6 strings × spacing; it is stretched to the neck area, so aim for a width : height of about **4.5 : 1**
  (e.g. 2700 × 600 px for a sharp image on Retina screens).

## Lining up the frets

By default fret wires are placed like on a real guitar (each fret 2^(1/12) narrower, room for half a fret after the 15th).
If the picture's frets don't match, measure each fret wire on the image as a fraction of its width and pass them to
`FretboardView.FretPositions` (15 numbers, fret 1 … 15), e.g.

```csharp
Board.FretPositions = [0.066, 0.128, 0.187, /* … */ 0.97];
```
