"""Builds every icon from the square neon logo (branding/logo-source.png, dark navy background).

Usage (macOS: needs sips and iconutil):
    python3 tools/build_icons.py branding/logo-source.png /tmp/icons
then copy everpoint.png, logo-mark.png, tray*.png into src/Everpoint.App/Assets and
icon-1024.png, everpoint.icns, everpoint.ico into branding/.
"""
import math, struct, subprocess, sys, os
from png_io import load, save

SRC = sys.argv[1]; OUT = sys.argv[2]
os.makedirs(OUT, exist_ok=True)
BG = (0, 1, 30)

def resize(src, dst, size):
    subprocess.run(['sips', '-z', str(size), str(size), src, '--out', dst], check=True, capture_output=True)

def rounded_icon(size, path):
    """macOS icon grid: a rounded square of 824/1024 with transparent margins, the logo filling it."""
    body = round(size * 824 / 1024); margin = (size - body) // 2; r = body * 0.225
    resize(SRC, 'tmp-body.png', body)
    w, h, src = load('tmp-body.png')
    px = [[(0, 0, 0, 0)] * size for _ in range(size)]
    for y in range(body):
        for x in range(body):
            # signed distance to the rounded square, for a smooth anti-aliased edge
            dx = max(r - x - 0.5, 0, x + 0.5 - (body - r)); dy = max(r - y - 0.5, 0, y + 0.5 - (body - r))
            d = math.hypot(dx, dy) - r if dx > 0 and dy > 0 else -1
            a = 1.0 if d <= -0.5 else 0.0 if d >= 0.5 else 0.5 - d
            if a > 0:
                c = src[y][x]; px[y + margin][x + margin] = (c[0], c[1], c[2], round(255 * a))
    save(path, size, size, px)

def glow_cutout(path_full):
    """The neon on a transparent background: alpha from brightness above the navy, colour un-blended."""
    w, h, src = load(SRC)
    px = []; x0, y0, x1, y1 = w, h, 0, 0
    for y in range(h):
        row = []
        for x in range(w):
            r, g, b, _ = src[y][x]
            light = max(r - BG[0], g - BG[1], (b - BG[2] - 25) * 1.2)
            a = max(0.0, min(1.0, (light - 10) / 150))
            if a < 0.02: row.append((0, 0, 0, 0)); continue
            col = tuple(max(0, min(255, round((c - k * (1 - a)) / a))) for c, k in zip((r, g, b), BG))
            row.append(col + (round(a * 255),))
            if a > 0.25: x0, y0, x1, y1 = min(x0, x), min(y0, y), max(x1, x), max(y1, y)
        px.append(row)
    # square crop around the drawing with a little room for the glow
    side = max(x1 - x0, y1 - y0) + 40; cx, cy = (x0 + x1) // 2, (y0 + y1) // 2
    sx, sy = max(0, cx - side // 2), max(0, cy - side // 2); side = min(side, w - sx, h - sy)
    save(path_full, side, side, [row[sx:sx + side] for row in px[sy:sy + side]])
    return side

def tinted(src_path, dst, color, boost=1.0):
    w, h, px = load(src_path)
    save(dst, w, h, [[color + (min(255, round(p[3] * boost)),) for p in row] for row in px])

rounded_icon(1024, f'{OUT}/icon-1024.png')
resize(f'{OUT}/icon-1024.png', f'{OUT}/everpoint.png', 256)          # window icon
glow_cutout('tmp-mark.png')
resize('tmp-mark.png', f'{OUT}/logo-mark.png', 96)                    # header (shown at 32 px, sharp on Retina)
resize('tmp-mark.png', f'{OUT}/tray.png', 44)                         # coloured tray icon (Windows / Linux)
resize('tmp-mark.png', 'tmp-tray.png', 44)
tinted('tmp-tray.png', f'{OUT}/tray-template.png', (0, 0, 0), boost=1.6)  # macOS menu bar: black, system tints it

# macOS .icns
iconset = 'everpoint.iconset'; os.makedirs(iconset, exist_ok=True)
for s in (16, 32, 128, 256, 512):
    resize(f'{OUT}/icon-1024.png', f'{iconset}/icon_{s}x{s}.png', s)
    resize(f'{OUT}/icon-1024.png', f'{iconset}/icon_{s}x{s}@2x.png', s * 2)
subprocess.run(['iconutil', '-c', 'icns', iconset, '-o', f'{OUT}/everpoint.icns'], check=True)

# Windows .ico (PNG-compressed entries)
sizes = (16, 24, 32, 48, 64, 128, 256); blobs = []
for s in sizes:
    resize(f'{OUT}/icon-1024.png', f'tmp-{s}.png', s); blobs.append(open(f'tmp-{s}.png', 'rb').read())
head = struct.pack('<HHH', 0, 1, len(sizes)); offset = 6 + 16 * len(sizes); entries = b''
for s, b in zip(sizes, blobs):
    entries += struct.pack('<BBBBHHII', s % 256, s % 256, 0, 0, 1, 32, len(b), offset); offset += len(b)
open(f'{OUT}/everpoint.ico', 'wb').write(head + entries + b''.join(blobs))
print('done')
