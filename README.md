# TrustTunnel UI — iOS (`ttui-client-ios`)

A simple, kid-friendly **TrustTunnel** VPN client for iOS built around the shared portable layer
[ttui-client-shared](https://github.com/trusttunnel-ui/ttui-client-shared) (`shared/` submodule).

## What's included

- `src/TrustTunnel.Platform.iOS` (`net10.0`) — portable, unit-tested iOS adapters:
  - `iOSAppPaths` — app container and App Group (`group.org.trusttunnel.ui`) paths;
  - `iOSSecretProtector` — AES-256-GCM envelope encryption backed by `IIosKeychainBridge` (App Group Keychain Sharing + legacy `plain1:` compatibility);
  - `iOSVpnBackend` / `iOSVpnSession` / `iOSPacketTunnelConfig` — `NEPacketTunnelProvider` session state machine, MTU clamping for iOS, JSON IPC config, and `RoutingCompiler` split-tunneling;
  - `iOSPrivilegeService`, `iOSStartupService`, `iOSProtocolService`, `iOSEmbeddedEngineManager`, `iOSTrafficMeter`.
- `src/TrustTunnel.iOS.App` (`net10.0-ios`) — native iOS UIKit head featuring:
  - `AppDelegate` — 3-tab UI (`Home`, `Servers`, `Settings`), animated breathing shield orb with haptic feedback (`UIImpactFeedbackGenerator`), one-tap **Turn On / Turn Off**, `tt://` deep-link handling, and `NETunnelProviderManager` bridge;
  - `Info.plist` (`CFBundleURLTypes` for `tt://`) and `Entitlements.plist` (App Group, Keychain Sharing, NetworkExtension packet-tunnel).
- `PacketTunnelExtension/` — Swift `NEPacketTunnelProvider` template and `Info.plist`.
- `tests/TrustTunnel.iOS.Tests` — unit tests for iOS adapters and packet tunnel lifecycle.

## Build and test

Portable adapters & tests (runs on Windows, Linux, macOS without Xcode/iOS workload):

```bash
dotnet build TrustTunnel.iOS.slnx -c Release
dotnet test TrustTunnel.iOS.slnx -c Release --no-build
```

Native iOS app (`net10.0-ios`, requires macOS + Xcode + `.NET` iOS workload):

```bash
dotnet workload install ios
dotnet build src/TrustTunnel.iOS.App/TrustTunnel.iOS.App.csproj -c Release
```

## Notes

- To complete packet forwarding inside `PacketTunnelExtension/PacketTunnelProvider.swift`, embed the compiled `TrustTunnelEngine.xcframework` and connect it to `self.packetFlow`.
- For remote GitHub Actions CI, push the updated `ttui-client-shared` commit referenced by `shared/`.

## Installation

- `ttui-client-ios-simulator-arm64.zip` — a Simulator `.app`; runs only in iOS Simulator on Apple Silicon.
- `ttui-client-ios-unsigned.ipa` — an **unsigned** app bundle. iOS refuses to install unsigned IPAs
  on real devices. To run on a device it must be re-signed with an Apple Developer signing
  certificate and provisioning profile (or built from Xcode with a development team selected).

## License

MIT, see [LICENSE](LICENSE). The official [TrustTunnel Client](https://github.com/TrustTunnel/TrustTunnelClient) engine is Apache-2.0.
