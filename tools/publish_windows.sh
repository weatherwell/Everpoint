#!/bin/bash
# Builds dist/Everpoint-windows/ (Everpoint.exe with the .NET runtime and every library next to it, icon included)
# and dist/Everpoint-windows.zip to send. Works from macOS/Linux too (cross-publishing).
# A folder, not a single .exe: native libraries (OpenAL for low-latency sound) are then found reliably.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/dist/Everpoint-windows"
rm -rf "$OUT"
dotnet publish "$ROOT/src/Everpoint.App/Everpoint.App.csproj" -c Release -r win-x64 --self-contained true -o "$OUT"
mv "$OUT/Everpoint.App.exe" "$OUT/Everpoint.exe"
rm -f "$OUT"/*.pdb
# recorded guitar tones are not bundled for Windows yet (sfizz.dll is still to be added): only synthesised tones
rm -f "$ROOT/dist/Everpoint-windows.zip"
(cd "$ROOT/dist" && ditto -c -k --keepParent Everpoint-windows Everpoint-windows.zip 2>/dev/null || zip -qr Everpoint-windows.zip Everpoint-windows)
echo "Done: $OUT/Everpoint.exe"
