# Sp UI — iOS (`sp-client-ios`)

A simple, kid-friendly **Sp** VPN client for iOS built around the shared portable layer
[sp-client-shared](https://github.com/sarproto/sp-client-shared) (`shared/` submodule).

## What's included

- `src/Sp.Platform.iOS` (`net10.0`) — portable, unit-tested iOS adapters:
  - `iOSAppPaths` — app container and App Group (`group.org.sp.ui`) paths;
  - `iOSSecretProtector` — AES-256-GCM envelope encryption backed by `IIosKeychainBridge` (App Group Keychain Sharing + legacy `plain1:` compatibility);
  - `iOSVpnBackend` / `iOSVpnSession` / `iOSPacketTunnelConfig` — `NEPacketTunnelProvider` session state machine, MTU clamping for iOS, full engine TOML + JSON diagnostics config, and `RoutingCompiler` split-tunneling;
  - `iOSPrivilegeService`, `iOSStartupService`, `iOSProtocolService`, `iOSEmbeddedEngineManager`, `iOSTrafficMeter`.
- `src/Sp.iOS.App` (`net10.0-ios`) — native iOS UIKit head featuring:
  - `AppDelegate` — 3-tab UI (`Home`, `Servers`, `Settings`), animated breathing shield orb with haptic feedback (`UIImpactFeedbackGenerator`), one-tap **Turn On / Turn Off**, `sar://` deep-link handling, and `NETunnelProviderManager` bridge;
  - `Info.plist` (`CFBundleURLTypes` for `sar://`) and `Entitlements.plist` (App Group, Keychain Sharing, NetworkExtension packet-tunnel).
- `PacketTunnelExtension/` — real Swift `NEPacketTunnelProvider` (`AGPacketTunnelProvider` from the official TrustTunnel Client 1.3.0 xcframework), XcodeGen project spec, `Info.plist`, and Network Extension/App Group entitlements;
- `scripts/build-extension.sh` — builds `SpTunnel.appex` for `iphoneos` or `iphonesimulator` and embeds it into the app bundle with the vendored `TrustTunnelClient.xcframework` and `VpnClientFramework.xcframework`;
- `third_party/TrustTunnel/TrustTunnelClient-ios-1.3.0.zip` — stripped official iOS SDK (Apache-2.0), unpacked automatically during extension build;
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

- `scripts/build-extension.sh` requires `xcodegen` (`brew install xcodegen`) and embeds `SpTunnel.appex` plus the official dynamic frameworks into `Sp.app/PlugIns`. The CI macOS runner performs this automatically for both Simulator and device builds.
- For real-device installation, sign both the app (`org.sp.ui.ios`) and extension (`org.sp.ui.ios.tunnel`) with a provisioning profile that includes the App Group `group.org.sp.ui` and Network Extension `packet-tunnel-provider` entitlement.
- For remote GitHub Actions CI, push the updated `sp-client-shared` commit referenced by `shared/`.

## Installation

- `sp-client-ios-simulator-arm64.zip` — a Simulator `.app`; runs only in iOS Simulator on Apple Silicon.
- `sp-client-ios-unsigned.ipa` — an **unsigned** app bundle. iOS refuses to install unsigned IPAs
  on real devices. To run on a device it must be re-signed with an Apple Developer signing
  certificate and provisioning profile (or built from Xcode with a development team selected).

## License

MIT, see [LICENSE](LICENSE). The official [Sp Client](https://github.com/TrustTunnel/TrustTunnelClient) engine is Apache-2.0.
