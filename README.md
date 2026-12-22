# Spui UI — iOS (`spui-client-ios`)

A simple, kid-friendly **Spui** VPN client for iOS built around the shared portable layer
[spui-client-shared](https://github.com/trusttunnel-ui/spui-client-shared) (`shared/` submodule).

## What's included

- `src/Spui.Platform.iOS` (`net10.0`) — portable, unit-tested iOS adapters:
  - `iOSAppPaths` — app container and App Group (`group.org.spui.ui`) paths;
  - `iOSSecretProtector` — AES-256-GCM envelope encryption backed by `IIosKeychainBridge` (App Group Keychain Sharing + legacy `plain1:` compatibility);
  - `iOSVpnBackend` / `iOSVpnSession` / `iOSPacketTunnelConfig` — `NEPacketTunnelProvider` session state machine, MTU clamping for iOS, JSON IPC config, and `RoutingCompiler` split-tunneling;
  - `iOSPrivilegeService`, `iOSStartupService`, `iOSProtocolService`, `iOSEmbeddedEngineManager`, `iOSTrafficMeter`.
- `src/Spui.iOS.App` (`net10.0-ios`) — native iOS UIKit head featuring:
  - `AppDelegate` — 3-tab UI (`Home`, `Servers`, `Settings`), animated breathing shield orb with haptic feedback (`UIImpactFeedbackGenerator`), one-tap **Turn On / Turn Off**, `sar://` deep-link handling, and `NETunnelProviderManager` bridge;
  - `Info.plist` (`CFBundleURLTypes` for `sar://`) and `Entitlements.plist` (App Group, Keychain Sharing, NetworkExtension packet-tunnel).
- `PacketTunnelExtension/` — Swift `NEPacketTunnelProvider` template and `Info.plist`.
- `tests/Spui.iOS.Tests` — unit tests for iOS adapters and packet tunnel lifecycle.

## Build and test

Portable adapters & tests (runs on Windows, Linux, macOS without Xcode/iOS workload):

```bash
dotnet build Spui.iOS.slnx -c Release
dotnet test Spui.iOS.slnx -c Release --no-build
```

Native iOS app (`net10.0-ios`, requires macOS + Xcode + `.NET` iOS workload):

```bash
dotnet workload install ios
dotnet build src/Spui.iOS.App/Spui.iOS.App.csproj -c Release
```

## Notes

- To complete packet forwarding inside `PacketTunnelExtension/PacketTunnelProvider.swift`, embed the compiled `SpuiEngine.xcframework` and connect it to `self.packetFlow`.
- For remote GitHub Actions CI, push the updated `spui-client-shared` commit referenced by `shared/`.

## Installation

- `spui-client-ios-simulator-arm64.zip` — a Simulator `.app`; runs only in iOS Simulator on Apple Silicon.
- `spui-client-ios-unsigned.ipa` — an **unsigned** app bundle. iOS refuses to install unsigned IPAs
  on real devices. To run on a device it must be re-signed with an Apple Developer signing
  certificate and provisioning profile (or built from Xcode with a development team selected).

## License

MIT, see [LICENSE](LICENSE). The official [Spui Client](https://github.com/Spui/SpuiClient) engine is Apache-2.0.
