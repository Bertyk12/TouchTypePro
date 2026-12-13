#!/bin/bash
# Builds TouchTypePro (release, universal when possible), packs the .app, signs ad-hoc,
# installs to /Applications and launches it (NO_INSTALL=1 → only build the .app).   ARCHS="arm64" ./build_and_install.sh  → single arch.
set -euo pipefail
cd "$(dirname "$0")"

NAME=TouchTypePro
ARCHS=${ARCHS:-"arm64 x86_64"}
OUT=build
APP="$OUT/$NAME.app"
DEST="/Applications/$NAME.app"

rm -rf "$OUT"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

echo "==> Compiling ($ARCHS)"
BINS=()
for arch in $ARCHS; do
    if swift build -c release --triple "$arch-apple-macosx14.0" --scratch-path ".build-$arch" 2>&1 | tail -3; then
        bin="$(swift build -c release --triple "$arch-apple-macosx14.0" --scratch-path ".build-$arch" --show-bin-path)/$NAME"
        if [ -x "$bin" ]; then BINS+=("$bin"); else echo "!! $arch build produced no binary, skipping"; fi
    else
        echo "!! $arch build failed, skipping"
    fi
done
[ ${#BINS[@]} -gt 0 ] || { echo "Build failed"; exit 1; }
if [ ${#BINS[@]} -gt 1 ]; then
    lipo -create "${BINS[@]}" -output "$APP/Contents/MacOS/$NAME"
else
    cp "${BINS[0]}" "$APP/Contents/MacOS/$NAME"
fi
lipo -info "$APP/Contents/MacOS/$NAME"

echo "==> Icon"
swiftc -O scripts/make_icon.swift -o "$OUT/make_icon"
"$OUT/make_icon" "$OUT/AppIcon.iconset"
iconutil -c icns "$OUT/AppIcon.iconset" -o "$APP/Contents/Resources/AppIcon.icns"
rm -rf "$OUT/AppIcon.iconset" "$OUT/make_icon"

cp Resources/Info.plist "$APP/Contents/Info.plist"
printf 'APPL????' > "$APP/Contents/PkgInfo"

echo "==> Signing (ad-hoc)"
codesign --force --deep --sign - --entitlements Resources/TouchTypePro.entitlements "$APP"
codesign --verify --deep --strict "$APP"

echo "==> Self-test"
"$APP/Contents/MacOS/$NAME" --selftest | tail -1

if [ "${NO_INSTALL:-0}" = "1" ]; then echo "Built $APP (NO_INSTALL=1)"; exit 0; fi

echo "==> Installing to $DEST"
pkill -x "$NAME" 2>/dev/null || true
sleep 0.5
rm -rf "$DEST"
ditto "$APP" "$DEST"
xattr -cr "$DEST" 2>/dev/null || true

echo "==> Launching"
open "$DEST"
echo "Done."
