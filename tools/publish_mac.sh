#!/bin/bash
# Builds dist/Everpoint.app — a real macOS application with its icon — and a zip to share it.
#   tools/publish_mac.sh            Apple Silicon (M1…)
#   tools/publish_mac.sh osx-x64    Intel Macs
set -euo pipefail
RID="${1:-osx-arm64}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/dist"
PUB="$OUT/publish-$RID"
FINAL="$OUT/Everpoint.app"
# The bundle is assembled and signed outside iCloud Drive: iCloud keeps adding Finder info that codesign refuses.
STAGE="$(mktemp -d)"
APP="$STAGE/Everpoint.app"
trap 'rm -rf "$STAGE"' EXIT
VERSION="1.0"

# 1. Compile in Release with the .NET runtime included (the user doesn't need .NET installed).
dotnet publish "$ROOT/src/Everpoint.App/Everpoint.App.csproj" -c Release -r "$RID" --self-contained true -o "$PUB"

# 2. Wrap it in the .app folder structure macOS expects.
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
ditto --norsrc --noextattr --noqtn "$PUB" "$APP/Contents/MacOS"
cp "$ROOT/branding/everpoint.icns" "$APP/Contents/Resources/everpoint.icns"
# recorded guitar tones (not in git): bundle them if they are installed on this Mac
SAMPLES="$HOME/Library/Application Support/Everpoint/Samples"
if [ -d "$SAMPLES" ]; then ditto --norsrc --noextattr --noqtn "$SAMPLES" "$APP/Contents/Resources/Samples"; fi
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Everpoint</string>
  <key>CFBundleDisplayName</key><string>Everpoint</string>
  <key>CFBundleIdentifier</key><string>app.everpoint</string>
  <key>CFBundleExecutable</key><string>Everpoint.App</string>
  <key>CFBundleIconFile</key><string>everpoint.icns</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleVersion</key><string>$VERSION</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSPrincipalClass</key><string>NSApplication</string>
</dict>
</plist>
PLIST

# 3. Ad-hoc signature: enough to run on this Mac (on another Mac: right-click → Open the first time).
# (iCloud and Finder attach extended attributes that codesign refuses, so they are cleared first)
xattr -cr "$APP"
codesign --force --deep --sign - "$APP"

codesign --verify --deep "$APP"

# 4. A zip that keeps the bundle intact, for sending; then the signed bundle goes to dist/.
rm -f "$OUT/Everpoint-mac-$RID.zip"
ditto -c -k --keepParent "$APP" "$OUT/Everpoint-mac-$RID.zip"
rm -rf "$FINAL"
ditto "$APP" "$FINAL"
echo "Done: $FINAL"
