<p align="center">
  <img src="https://raw.githubusercontent.com/sarproto/.github/main/assets/banners/sp-client-ios.svg" alt="SarProto for iOS" width="100%" />
</p>

<p align="center">
  <a href="https://github.com/sarproto/sp-client-ios/actions/workflows/ci.yml"><img src="https://github.com/sarproto/sp-client-ios/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <a href="https://github.com/sarproto/sp-client-ios/releases/latest"><img src="https://img.shields.io/github/v/release/sarproto/sp-client-ios?color=5B8DEF&label=release" alt="Latest Release" /></a>
  <a href="https://sarproto.github.io/clients/ios"><img src="https://img.shields.io/badge/docs-sarproto.github.io-8B5CF6" alt="Docs" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-10D99B" alt="MIT License" /></a>
</p>

<p align="center">
  <a href="https://sarproto.github.io/">Website</a> ·
  <a href="https://sarproto.github.io/clients/ios">Docs</a> ·
  <a href="https://github.com/sarproto/sp-panel">Panel</a> ·
  <a href="https://github.com/sarproto/sarproto">Protocol</a> ·
  <a href="https://github.com/sarproto/sp-client-windows">Windows</a> ·
  <a href="https://github.com/sarproto/sp-client-macos">macOS</a> ·
  <a href="https://github.com/sarproto/sp-client-android">Android</a> ·
  <a href="https://github.com/sarproto/sp-client-shared">Shared Core</a>
</p>

# SarProto for iOS

An open-source native iOS VPN client built with **.NET 10 for iOS (UIKit)**, `NEPacketTunnelProvider`, and the shared portable [sp-client-shared](https://github.com/sarproto/sp-client-shared) core (`shared/` submodule). Powered by the upstream **TrustTunnel iOS SDK** (`TrustTunnelClient.xcframework` v1.3.0, Apache-2.0).

## What's included

- **`src/Sp.Platform.iOS`** (`net10.0`) — portable, unit-tested iOS adapters:
  - `iOSAppPaths` — app container and App Group (`group.org.sp.ui`) paths;
  - `iOSSecretProtector` — AES-256-GCM envelope encryption backed by `IIosKeychainBridge` (App Group Keychain Sharing + legacy `plain1:` compatibility);
  - `iOSVpnBackend` (`SupportsProxyMode = false`) — `NEPacketTunnelProvider` session state machine, MTU clamping (`576..1400`), and split-tunneling route compiler;
  - `iOSEmbeddedEngineManager` — reports bundled `TrustTunnelClient.xcframework` v1.3.0.
- **`src/Sp.iOS.App`** (`net10.0-ios`) — native UIKit app head featuring:
  - 5-tab UI (`Home`, `Servers`, `Routing`, `Logs`, `Settings`) with VoiceOver labels, animated orbital shield (`CADisplayLink` paused in background), haptic feedback, dark/light themes, swipe-to-delete servers, Kill Switch (On-Demand rule), and `sar://`/`tt://` deep-link import;
  - `IosKeychainBridge` — persistent `SecKeyChain` storage with safe unsigned Simulator fallback;
  - `NetworkExtensionBridge` — `NEVpnConnection.StatusDidChangeNotification` observer, fail-fast error handling, proper disconnect wait, and App Group configuration;
  - `Assets.xcassets` (`AppIcon.appiconset`, `LaunchLogo.imageset`) and `LaunchScreen.storyboard`.
- **`PacketTunnelExtension/`** — Swift `NEPacketTunnelProvider` (`AGPacketTunnelProvider` from TrustTunnel Client v1.3.0) with App Group and Keychain Sharing entitlements.
- **`scripts/build-extension.sh`** — builds `SpTunnel.appex`, syncs bundle version from `SpiOS.app`, and embeds the frameworks into `SpiOS.app/PlugIns`.
- **`tests/Sp.iOS.Tests`** — unit tests for iOS adapters and packet tunnel configuration.

## Installation

- `sp-client-ios-simulator-arm64.zip` — Simulator bundle (`SpiOS.app`) for Apple Silicon iOS Simulator.
- `sp-client-ios-unsigned.ipa` — **unsigned** IPA bundle. iOS requires re-signing with an Apple Developer certificate and provisioning profile (App Group `group.org.sp.ui`, Network Extension `packet-tunnel-provider`, and Keychain Sharing) before installing on a physical device.

## Build and test

Portable adapters & tests (any OS):

```bash
git clone --recursive https://github.com/sarproto/sp-client-ios.git
cd sp-client-ios

python3 shared/scripts/check-ui-contract.py --repo .
dotnet build Sp.iOS.slnx -c Release
dotnet test Sp.iOS.slnx -c Release --no-build
```

Native iOS app (`net10.0-ios`, requires macOS + Xcode + `xcodegen` + `.NET` iOS workload):

```bash
dotnet workload install ios
dotnet build src/Sp.iOS.App/Sp.iOS.App.csproj -c Release
```

Full documentation is available at [https://sarproto.github.io/clients/ios](https://sarproto.github.io/clients/ios).

## Attribution & License

Application code is licensed under the **MIT License** ([LICENSE](LICENSE)). The bundled **TrustTunnel Client** iOS SDK (v1.3.0, AdGuard Software Limited / TrustTunnel) is licensed under **Apache-2.0**; see `third_party/TrustTunnel/LICENSE`.
