#!/usr/bin/env bash
set -euo pipefail

CONFIG="${1:-Release}"
SDK="${2:-iphonesimulator}"
APP="${3:?usage: build-extension.sh <Release|Debug> <iphonesimulator|iphoneos> <path/to/App.app> [archs]}"
ARCHS="${4:-arm64}"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if ! command -v xcodegen >/dev/null 2>&1; then
    echo "error: xcodegen is required to build the packet tunnel extension (brew install xcodegen)." >&2
    exit 1
fi
if [ ! -d "$APP" ]; then
    echo "error: app bundle not found: $APP" >&2
    exit 1
fi

VENDOR="$ROOT/third_party/TrustTunnel"
if [ ! -d "$VENDOR/TrustTunnelClient.xcframework" ] || [ ! -d "$VENDOR/VpnClientFramework.xcframework" ]; then
    unzip -q -o "$VENDOR/TrustTunnelClient-ios-1.3.0.zip" -d "$VENDOR"
fi

BUILD_DIR="$(mktemp -d)"
cleanup() {
    rm -rf "$BUILD_DIR" "$ROOT/PacketTunnelExtension/SpTunnel.xcodeproj"
}
trap cleanup EXIT

xcodegen generate --spec "$ROOT/PacketTunnelExtension/project.yml" >/dev/null

xcodebuild build \
    -project "$ROOT/PacketTunnelExtension/SpTunnel.xcodeproj" \
    -scheme SpTunnel \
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

PLATFORM="$SDK"
EXTENSION="$BUILD_DIR/Build/Products/${CONFIG}-${PLATFORM}/SpTunnel.appex"
if [ ! -d "$EXTENSION" ]; then
    echo "error: built extension not found at $EXTENSION" >&2
    exit 1
fi

mkdir -p "$APP/PlugIns"
rm -rf "$APP/PlugIns/SpTunnel.appex"
cp -R "$EXTENSION" "$APP/PlugIns/SpTunnel.appex"

echo "Embedded SpTunnel.appex into $APP/PlugIns"
