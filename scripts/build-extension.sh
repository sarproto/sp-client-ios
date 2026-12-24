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
# The vendor SDK 1.3.0 was built with Swift 6.4, which prints module selectors
# (Module::Type) in its textual swiftinterfaces. Xcode 26.3 (Swift 6.2) on the
# Intel macOS runner cannot parse that syntax, but every selector used here is
# unambiguous and has an equivalent legacy spelling.
python3 - "$VENDOR" <<'PY'
import pathlib, re, sys
vendor = pathlib.Path(sys.argv[1])
for path in vendor.rglob("*.swiftinterface"):
    text = path.read_text(encoding="utf-8")
    text = text.replace("TrustTunnelClient::Logger.TrustTunnelClient::LogLevel", "Logger.LogLevel")
    text = text.replace("TrustTunnelClient::Logger.TrustTunnelClient::Callback", "Logger.Callback")
    text = re.sub(r"\b(?:Swift|Foundation|NetworkExtension|ObjectiveC|TrustTunnelClient)::", "", text)
    path.write_text(text, encoding="utf-8")
PY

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

PLATFORM="$SDK"
EXTENSION="$BUILD_DIR/Build/Products/${CONFIG}-${PLATFORM}/SaturnTunnel.appex"
if [ ! -d "$EXTENSION" ]; then
    echo "error: built extension not found at $EXTENSION" >&2
    exit 1
fi

mkdir -p "$APP/PlugIns"
rm -rf "$APP/PlugIns/SaturnTunnel.appex"
cp -R "$EXTENSION" "$APP/PlugIns/SaturnTunnel.appex"

if [ -x /usr/libexec/PlistBuddy ] && [ -f "$APP/Info.plist" ] && [ -f "$APP/PlugIns/SaturnTunnel.appex/Info.plist" ]; then
    APP_VER="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$APP/Info.plist" 2>/dev/null || true)"
    APP_BUILD="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleVersion' "$APP/Info.plist" 2>/dev/null || true)"
    [ -n "$APP_VER" ] && /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $APP_VER" "$APP/PlugIns/SaturnTunnel.appex/Info.plist" || true
    [ -n "$APP_BUILD" ] && /usr/libexec/PlistBuddy -c "Set :CFBundleVersion $APP_BUILD" "$APP/PlugIns/SaturnTunnel.appex/Info.plist" || true
fi

echo "Embedded SaturnTunnel.appex into $APP/PlugIns"
