#!/bin/bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
cd "$ROOT"

SDK="$(xcrun --show-sdk-path)"
DIST="$ROOT/dist"
APP="$DIST/Rivo Launcher.app"
MACOS="$APP/Contents/MacOS"
RES="$APP/Contents/Resources"
BIN="$DIST/ErisedAILauncher"
VERSION="1.0.1"
ZIP="$DIST/Rivo-Launcher-$VERSION-macOS.zip"
ARCHS="${ARCHS:-arm64 x86_64}"

mkdir -p "$DIST"
rm -rf "$APP" "$BIN" "$DIST/Erised AI Launcher.app" \
  "$DIST/ErisedAILauncher-arm64" "$DIST/ErisedAILauncher-x86_64" \
  "$DIST/Erised-AI-Launcher-1.0.0-macOS.zip" \
  "$DIST/Rivo-Launcher-1.0.0-macOS.zip" \
  "$ZIP"

# Command Line Tools on this machine cannot compile Package.swift
# (PackageDescription linker mismatch). Compile the SwiftUI app with swiftc.
#
# CLT 6.1.2 also ships two identical SwiftBridging modulemaps
# (module.modulemap + bridging.modulemap). swiftc then fails to import Foundation.
# Shadow the resource-dir so only bridging.modulemap remains.
RESOURCE_DIR="$(swiftc -print-target-info | python3 -c 'import json,sys; print(json.load(sys.stdin)["paths"]["runtimeResourcePath"])')"
SWIFT_INCLUDE="$(cd "$RESOURCE_DIR/../../include/swift" && pwd)"
if [[ -f "$SWIFT_INCLUDE/module.modulemap" && -f "$SWIFT_INCLUDE/bridging.modulemap" ]]; then
  OVERLAY="$ROOT/.swift-overlay"
  mkdir -p "$OVERLAY/usr/include/swift"
  ln -sfn "$(cd "$RESOURCE_DIR/.." && pwd)" "$OVERLAY/usr/lib"
  ln -sfn "$(cd "$RESOURCE_DIR/../../bin" && pwd)" "$OVERLAY/usr/bin"
  cp "$SWIFT_INCLUDE/bridging" "$OVERLAY/usr/include/swift/"
  cp "$SWIFT_INCLUDE/bridging.modulemap" "$OVERLAY/usr/include/swift/"
  RESOURCE_DIR="$OVERLAY/usr/lib/swift"
fi

compile_arch() {
  local arch="$1"
  local out="$2"
  swiftc -parse-as-library -whole-module-optimization -Onone -swift-version 5 \
    -sdk "$SDK" \
    -target "${arch}-apple-macosx14.0" \
    -resource-dir "$RESOURCE_DIR" \
    -module-name ErisedAILauncher \
    -framework SwiftUI \
    -framework AppKit \
    -framework Security \
    -framework CryptoKit \
    -lsqlite3 \
    -o "$out" \
    Sources/ErisedAILauncher/*.swift
}

SLICES=()
for arch in $ARCHS; do
  slice="$DIST/ErisedAILauncher-$arch"
  echo "COMPILE $arch"
  compile_arch "$arch" "$slice"
  SLICES+=("$slice")
done

if [[ ${#SLICES[@]} -eq 1 ]]; then
  cp "${SLICES[0]}" "$BIN"
else
  lipo -create "${SLICES[@]}" -o "$BIN"
fi
lipo -info "$BIN"
rm -f "${SLICES[@]}"

mkdir -p "$MACOS" "$RES"
cp "$BIN" "$MACOS/ErisedAILauncher"
cp "$ROOT/packaging/Info.plist" "$APP/Contents/Info.plist"
cp "$ROOT/Sources/ErisedAILauncher/Resources/"*.png "$RES/"

ICONSET="$DIST/AppIcon.iconset"
rm -rf "$ICONSET"
mkdir -p "$ICONSET"
SOURCE="$ROOT/Sources/ErisedAILauncher/Resources/app-icon.png"
for size in 16 32 64 128 256 512; do
  sips -z "$size" "$size" "$SOURCE" --out "$ICONSET/icon_${size}x${size}.png" >/dev/null
  double=$((size * 2))
  if [[ $double -le 1024 ]]; then
    sips -z "$double" "$double" "$SOURCE" --out "$ICONSET/icon_${size}x${size}@2x.png" >/dev/null
  fi
done
iconutil -c icns "$ICONSET" -o "$RES/AppIcon.icns"
rm -rf "$ICONSET"

chmod +x "$MACOS/ErisedAILauncher"
codesign --force --sign - --timestamp=none "$APP" >/dev/null

SELF_TEST_LOG="$DIST/self-test.log"
"$MACOS/ErisedAILauncher" --self-test --self-test-log="$SELF_TEST_LOG"

ditto -c -k --keepParent "$APP" "$ZIP"

echo "APP $APP"
echo "ZIP $ZIP"
echo "SELFTEST $SELF_TEST_LOG"
echo "ARCH $(lipo -info "$MACOS/ErisedAILauncher")"
