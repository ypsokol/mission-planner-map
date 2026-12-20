#!/usr/bin/env bash
# Package the release zip from ./out (run ./build-offline.sh first).
set -euo pipefail
ROOT="$(realpath "$(dirname "${BASH_SOURCE[0]}")/..")"
cd "$ROOT"
VER="$(grep -oP '(?<=<Version>)[^<]+' Directory.Build.props | head -1)"
NAME="MissionMap-$VER"
DIST="$ROOT/dist"
rm -rf "$DIST"; mkdir -p "$DIST/$NAME/plugin" "$DIST/$NAME/plugin-side-by-side" "$DIST/$NAME/source"
cp out/plugin/MissionMap.dll "$DIST/$NAME/plugin/"
cp out/plugin-side-by-side/MissionMap2.dll "$DIST/$NAME/plugin-side-by-side/"
cp README.md "$DIST/$NAME/"
cp docs/MissionMap-guide-ru.png "$DIST/$NAME/"
mkdir -p "$DIST/$NAME/previews"; cp out/previews/*.png "$DIST/$NAME/previews/"
# source without build output
tar -C "$ROOT" --exclude='./dist' --exclude='./out' --exclude='*/bin' --exclude='*/obj' --exclude='*/bin.sbs' --exclude='*/obj.sbs' \
    --exclude='./bin' --exclude='./obj' -cf - . | tar -C "$DIST/$NAME/source" -xf -
(cd "$DIST" && rm -f "$NAME.zip" && zip -qr "$NAME.zip" "$NAME")
echo "$DIST/$NAME.zip"
