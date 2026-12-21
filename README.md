# TrustTunnel UI — iOS (`ttui-client-ios`)

> **Status: port not started yet.** The repository currently contains only this description and the
> license — there is no iOS client source code yet.

A client for the **TrustTunnel** VPN protocol for iOS. The platform-independent core (models,
`tt://`/TOML, routing, subscriptions, `ConnectionController`, ViewModels) is already available in
[ttui-client-shared](https://github.com/trusttunnel-ui/ttui-client-shared); the working Windows version
lives in [ttui-client-windows](https://github.com/trusttunnel-ui/ttui-client-windows).

## What will appear in this repository

The porting checklist and contracts are in
[PORTING.md](https://github.com/trusttunnel-ui/ttui-client-shared/blob/main/docs/PORTING.md).

- An iOS UI head (.NET MAUI or SwiftUI) built around the same `MainViewModel` and sections:
  `dashboard`, `servers`, `routing`, `logs`, `settings`.
- The `TrustTunnel.Platform.iOS` project with adapters for the `TrustTunnel.Core.Platform` contracts:
  - `IAppPaths` — the app container (`FileSystem.AppDataDirectory`);
  - `ISecretProtector` — Keychain (`kSecClassGenericPassword`), App Group + Keychain Sharing to share
    secrets with the extension;
  - `ISystemProxy`, `IProcessResolver` — `UnsupportedSystemProxy` / `NullProcessResolver`;
  - `IPrivilegeService` — elevation not supported;
  - `IStartupService` — not supported;
  - `IUrlProtocolService` — `CFBundleURLTypes` for the `tt://` scheme in `Info.plist`;
  - `ITrafficMeter` — `NEPacketTunnelFlow` counters;
  - `INetworkProbe`, `IUiDispatcher`, `IEngineManager` ("embedded in the app" stub).
- A dedicated `IVpnBackend`/`IVpnSession` on top of `NEPacketTunnelProvider` (a separate extension
  target, entitlement `com.apple.developer.networking.networkextension` of type `packet-tunnel`) and the
  embedded TrustTunnel library; child processes are forbidden on iOS, `DesktopVpnBackend` is not used.
- The shared code is connected as the `shared/` git submodule
  (`git submodule add https://github.com/trusttunnel-ui/ttui-client-shared.git shared`).

## Build

Not applicable yet: there is no source code in this repository. CI auto-detects a .NET solution
(`*.sln`/`*.slnx`), a SwiftPM package (`Package.swift`) or an Xcode project as soon as one is added.

## License

MIT, see [LICENSE](LICENSE). The official [TrustTunnel Client](https://github.com/TrustTunnel/TrustTunnelClient)
engine is Apache-2.0.
