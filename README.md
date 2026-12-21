# TrustTunnel UI — iOS (`ttui-client-ios`)

> **Статус: порт ещё не начат.** В репозитории пока только описание и лицензия — исходного кода
> iOS-клиента ещё нет.

Клиент VPN-протокола **TrustTunnel** для iOS. Платформенно-независимое ядро (модели, `tt://`/TOML,
маршрутизация, подписки, `ConnectionController`, ViewModels) уже готово и лежит в
[ttui-client-shared](https://github.com/trusttunnel-ui/ttui-client-shared); рабочая Windows-версия —
в [ttui-client-windows](https://github.com/trusttunnel-ui/ttui-client-windows).

## Что должно появиться в этом репозитории

Чек-лист порта и контракты — в
[PORTING.md](https://github.com/trusttunnel-ui/ttui-client-shared/blob/main/docs/PORTING.md).

- UI-голова на iOS (.NET MAUI или SwiftUI) по тем же `MainViewModel` и разделам:
  `dashboard`, `servers`, `routing`, `logs`, `settings`.
- Проект `TrustTunnel.Platform.iOS` с адаптерами контрактов `TrustTunnel.Core.Platform`:
  - `IAppPaths` — контейнер приложения (`FileSystem.AppDataDirectory`);
  - `ISecretProtector` — Keychain (`kSecClassGenericPassword`), App Group + Keychain Sharing для
    обмена секретами с extension;
  - `ISystemProxy`, `IProcessResolver` — `UnsupportedSystemProxy` / `NullProcessResolver`;
  - `IPrivilegeService` — повышение прав не поддерживается;
  - `IStartupService` — не поддерживается;
  - `IUrlProtocolService` — `CFBundleURLTypes` для схемы `tt://` в `Info.plist`;
  - `ITrafficMeter` — счётчики `NEPacketTunnelFlow`;
  - `INetworkProbe`, `IUiDispatcher`, `IEngineManager` (заглушка «встроен в приложение»).
- Собственный `IVpnBackend`/`IVpnSession` поверх `NEPacketTunnelProvider` (отдельный target
  расширения, entitlement `com.apple.developer.networking.networkextension` типа `packet-tunnel`) и
  встроенной библиотеки TrustTunnel; дочерние процессы на iOS запрещены, `DesktopVpnBackend`
  не используется.
- Общий код подключается git-сабмодулем `shared/`
  (`git submodule add https://github.com/trusttunnel-ui/ttui-client-shared.git shared`).

## Сборка

Пока не применимо: исходного кода в репозитории нет.

## Лицензия

MIT, см. [LICENSE](LICENSE). Официальный движок [TrustTunnel Client](https://github.com/TrustTunnel/TrustTunnelClient) —
Apache-2.0.
