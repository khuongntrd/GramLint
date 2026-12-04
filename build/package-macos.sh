#!/usr/bin/env bash
# Builds GramLint.app (menu-bar app, no Dock icon).
# Usage: build/package-macos.sh [osx-arm64|osx-x64] [version, e.g. 1.2.3]
set -euo pipefail
RID="${1:-osx-arm64}"
VERSION="${2:-}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/artifacts/$RID"
APP="$OUT/GramLint.app"

rm -rf "$OUT"
dotnet publish "$ROOT/src/GramLint/GramLint.csproj" -c Release -r "$RID" --self-contained -o "$OUT/publish" \
  ${VERSION:+-p:Version="$VERSION"}

mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$OUT/publish/." "$APP/Contents/MacOS/"
cp "$ROOT/build/Info.plist" "$APP/Contents/Info.plist"
if [ -n "$VERSION" ]; then
  /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString ${VERSION%%-*}" "$APP/Contents/Info.plist"
  /usr/libexec/PlistBuddy -c "Set :CFBundleVersion ${BUILD_NUMBER:-1}" "$APP/Contents/Info.plist"
fi

# App icon
ICONSET="$OUT/GramLint.iconset"; mkdir -p "$ICONSET"
# app-macos.png: 1024×1024 logo on the standard macOS rounded tile
for s in 16 32 128 256 512; do
  sips -z $s $s "$ROOT/src/GramLint/Assets/app-macos.png" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) "$ROOT/src/GramLint/Assets/app-macos.png" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/GramLint.icns"

# Ad-hoc signature: gives the app a stable identity so the Accessibility grant sticks.
# For distribution, sign with a Developer ID and notarize instead.
codesign --force --deep --sign - "$APP"
echo "Built $APP"
