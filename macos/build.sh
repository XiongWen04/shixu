#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
CONFIG="${1:?Usage: bash macos/build.sh public-config.json [output-directory]}"
OUT="${2:-dist/macos}"
mkdir -p "$OUT"
OUT="$(cd "$OUT" && pwd)"
APP="$OUT/拾序.app"
if [ -e "$APP" ]; then echo 'Output app already exists; choose a new output directory.' >&2; exit 1; fi
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp macos/Info.plist "$APP/Contents/Info.plist"
node macos/prepare.mjs --config "$CONFIG" --output "$APP/Contents/Resources/Web"
ICON="$OUT/AppIcon.iconset"
mkdir -p "$ICON"
for size in 16 32 128 256 512; do
  sips -z "$size" "$size" src/AppLogo.png --out "$ICON/icon_${size}x${size}.png" >/dev/null
  twice=$((size * 2))
  sips -z "$twice" "$twice" src/AppLogo.png --out "$ICON/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$ICON" -o "$APP/Contents/Resources/AppIcon.icns"
xcrun swiftc -swift-version 5 -target arm64-apple-macos14.0 -O -import-objc-header macos/native/PowerConstants.h -framework AppKit -framework WebKit -framework Network -framework IOKit -framework Security macos/native/Store.swift macos/native/Server.swift macos/native/Login.swift macos/native/App.swift -o "$APP/Contents/MacOS/拾序"
codesign --force --deep --sign - "$APP"
codesign --verify --deep --strict "$APP"
xcrun swiftc -swift-version 5 -target arm64-apple-macos14.0 -framework Network -framework Security macos/native/Store.swift macos/native/Server.swift macos/native/Login.swift macos/tests/native-tests.swift -o "$OUT/native-tests"
"$OUT/native-tests"
"$APP/Contents/MacOS/拾序" --self-test-root "$OUT/self-test-$(uuidgen)" &
pid=$!
( sleep 90; kill "$pid" 2>/dev/null || true ) &
watchdog=$!
set +e
wait "$pid"
result=$?
kill "$watchdog" 2>/dev/null || true
set -e
if [ "$result" -ne 0 ]; then echo 'WKWebView self-test failed' >&2; exit "$result"; fi
ditto -c -k --sequesterRsrc --keepParent "$APP" "$OUT/拾序-mac-arm64.app.zip"
STAGE="$OUT/dmg-stage"
mkdir -p "$STAGE"
ditto "$APP" "$STAGE/拾序.app"
ln -s /Applications "$STAGE/Applications"
hdiutil create -volname '拾序' -srcfolder "$STAGE" -ov -format UDZO "$OUT/拾序-mac-arm64.dmg"
(cd "$OUT" && shasum -a 256 拾序-mac-arm64.app.zip 拾序-mac-arm64.dmg > SHA256SUMS.txt)
echo "Built ad-hoc signed app (no Apple Developer ID notarization): $OUT"
