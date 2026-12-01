# Everpoint logo and icons

- `logo-source.png` — the original neon logo (winged plane, night navy background), 1254 × 1254.
- `icon-1024.png` — app icon on the macOS grid (rounded square, transparent margins).
- `everpoint.icns` — macOS app icon (for an .app bundle); `everpoint.ico` — Windows .exe icon (used by the csproj).
- In the app (`src/Everpoint.App/Assets`): `everpoint.png` (window icon), `logo-mark.png` (the neon cut out of its
  background, header), `tray.png` (coloured tray icon) and `tray-template.png` (black, macOS menu bar).

Everything is generated from `logo-source.png`:

```bash
python3 tools/build_icons.py branding/logo-source.png /tmp/icons
```
