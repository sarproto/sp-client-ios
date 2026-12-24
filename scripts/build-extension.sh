#!/usr/bin/env bash
set -euo pipefail

CONFIG="${1:-Release}"
SDK="${2:-iphonesimulator}"
APP="${3:?usage: build-extension.sh <Release|Debug> <iphonesimulator|iphoneos> <path/to/App.app> [archs]}"
ARCHS="${4:-arm64}"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if ! command -v xcodegen >/dev/null 2>&1; then
    echo "error: xcodegen is required (brew install xcodegen)." >&2
    exit 1
fi
if [ ! -d "$APP" ]; then
    echo "error: app bundle not found: $APP" >&2
    exit 1
fi
if [ ! -d "$ROOT/third_party/saturn/SaturnCore.xcframework" ]; then
    echo "error: build SaturnCore.xcframework from saturn/crates/saturn-ffi first." >&2
    exit 1
fi

BUILD_DIR="$(mktemp -d)"
cleanup() {
    rm -rf "$BUILD_DIR" "$ROOT/PacketTunnelExtension/SaturnTunnel.xcodeproj"
}
trap cleanup EXIT

xcodegen generate --spec "$ROOT/PacketTunnelExtension/project.yml" >/dev/null
xcodebuild build \
    -project "$ROOT/PacketTunnelExtension/SaturnTunnel.xcodeproj" \
    -scheme SaturnTunnel \
    -configuration "$CONFIG" \
    -sdk "$SDK" \
    -derivedDataPath "$BUILD_DIR" \
    ARCHS="$ARCHS" \
    ONLY_ACTIVE_ARCH=NO \
    CODE_SIGNING_ALLOWED=NO \
    CODE_SIGNING_REQUIRED=NO \
    CODE_SIGN_IDENTITY="" \
    CODE_SIGN_ENTITLEMENTS="$ROOT/PacketTunnelExtension/PacketTunnelExtension.entitlements" \
    >/dev/null

EXTENSION="$BUILD_DIR/Build/Products/${CONFIG}-${SDK}/SaturnTunnel.appex"
mkdir -p "$APP/PlugIns"
rm -rf "$APP/PlugIns/SaturnTunnel.appex"
cp -R "$EXTENSION" "$APP/PlugIns/SaturnTunnel.appex"
echo "Embedded SaturnTunnel.appex into $APP/PlugIns"
