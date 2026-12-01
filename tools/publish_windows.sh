#!/bin/bash
# Builds dist/Everpoint-windows/Everpoint.exe — one file with the .NET runtime inside, icon included.
# Works from macOS/Linux too (cross-publishing); run it on any machine with the .NET SDK.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/dist/Everpoint-windows"
rm -rf "$OUT"
dotnet publish "$ROOT/src/Everpoint.App/Everpoint.App.csproj" -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$OUT"
mv "$OUT/Everpoint.App.exe" "$OUT/Everpoint.exe"
rm -f "$OUT"/*.pdb
echo "Done: $OUT/Everpoint.exe"
