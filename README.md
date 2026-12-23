# Sp UI — iOS (`sp-client-ios`)

A simple, kid-friendly **Sp** VPN client for iOS built around the shared portable layer
[sp-client-shared](https://github.com/sarproto/sp-client-shared) (`shared/` submodule).

## What's included

- `src/Sp.Platform.iOS` (`net10.0`) — portable, unit-tested iOS adapters:
  - `iOSAppPaths` — app container and App Group (`group.org.sp.ui`) paths;
  - `iOSSecretProtector` — AES-256-GCM envelope encryption backed by `IIosKeychainBridge` (App Group Keychain Sharing + legacy `plain1:` compatibility);
  - `iOSVpnBackend` / `iOSVpnSession` / `iOSPacketTunnelConfig` — `NEPacketTunnelProvider` session state machine, MTU clamping for iOS, JSON IPC config, and `RoutingCompiler` split-tunneling;
  - `iOSPrivilegeService`, `iOSStartupService`, `iOSProtocolService`, `iOSEmbeddedEngineManager`, `iOSTrafficMeter`.
- `src/Sp.iOS.App` (`net10.0-ios`) — native iOS UIKit head featuring:
  - `AppDelegate` — 3-tab UI (`Home`, `Servers`, `Settings`), animated breathing shield orb with haptic feedback (`UIImpactFeedbackGenerator`), one-tap **Turn On / Turn Off**, `sar://` deep-link handling, and `NETunnelProviderManager` bridge;
  - `Info.plist` (`CFBundleURLTypes` for `sar://`) and `Entitlements.plist` (App Group, Keychain Sharing, NetworkExtension packet-tunnel).
- `PacketTunnelExtension/` — Swift `NEPacketTunnelProvider` template and `Info.plist`.
- `tests/Sp.iOS.Tests` — unit tests for iOS adapters and packet tunnel lifecycle.

## Build and test

Portable adapters & tests (runs on Windows, Linux, macOS without Xcode/iOS workload):

```bash
dotnet build Sp.iOS.slnx -c Release
dotnet test Sp.iOS.slnx -c Release --no-build
```

Native iOS app (`net10.0-ios`, requires macOS + Xcode + `.NET` iOS workload):

```bash
dotnet workload install ios
dotnet build src/Sp.iOS.App/Sp.iOS.App.csproj -c Release
```

## Notes

- To complete packet forwarding inside `PacketTunnelExtension/PacketTunnelProvider.swift`, embed the compiled `SpEngine.xcframework` and connect it to `self.packetFlow`.
- For remote GitHub Actions CI, push the updated `sp-client-shared` commit referenced by `shared/`.

## Installation

- `sp-client-ios-simulator-arm64.zip` — a Simulator `.app`; runs only in iOS Simulator on Apple Silicon.
- `sp-client-ios-unsigned.ipa` — an **unsigned** app bundle. iOS refuses to install unsigned IPAs
  on real devices. To run on a device it must be re-signed with an Apple Developer signing
  certificate and provisioning profile (or built from Xcode with a development team selected).

## License

MIT, see [LICENSE](LICENSE). The official [Sp Client](https://github.com/TrustTunnel/TrustTunnelClient) engine is Apache-2.0.
