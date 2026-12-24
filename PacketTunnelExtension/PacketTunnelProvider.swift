import NetworkExtension
import Foundation
import SaturnCore

/// Native iOS NetworkExtension Packet Tunnel powered by SATURN v1.0 Rust core (`SaturnCore.xcframework`).
final class PacketTunnelProvider: NEPacketTunnelProvider {
    private var handle: OpaquePointer?
    private let stateLock = NSLock()
    private var isRunning = false
    private var recentLogs: [String] = []

    override func startTunnel(options: [String: NSObject]?, completionHandler: @escaping (Error?) -> Void) {
        guard
            let proto = protocolConfiguration as? NETunnelProviderProtocol,
            let configDict = proto.providerConfiguration,
            let configJson = configDict["config_json"] as? String
        else {
            completionHandler(NSError(domain: "org.saturn.ios", code: 1, userInfo: [NSLocalizedDescriptionKey: "Missing Saturn config_json"]))
            return
        }

        let mtu = (configDict["mtu"] as? NSNumber)?.intValue ?? 1280
        let settings = NEPacketTunnelNetworkSettings(tunnelRemoteAddress: "172.20.2.1")
        let ipv4 = NEIPv4Settings(addresses: ["172.20.2.13"], subnetMasks: ["255.255.255.255"])
        ipv4.includedRoutes = [NEIPv4Route.default()]
        settings.ipv4Settings = ipv4
        settings.dnsSettings = NEDNSSettings(servers: (configDict["dns"] as? [String]) ?? ["1.1.1.1", "1.0.0.1"])
        settings.mtu = NSNumber(value: max(576, min(1400, mtu)))

        setTunnelNetworkSettings(settings) { [weak self] err in
            guard let self else {
                completionHandler(err)
                return
            }
            if let err {
                completionHandler(err)
                return
            }

            let ctx = Unmanaged.passUnretained(self).toOpaque()
            var callbacks = SaturnCallbacks(
                ctx: ctx,
                on_state: { rawCtx, state, detail in
                    guard let rawCtx else { return }
                    let me = Unmanaged<PacketTunnelProvider>.fromOpaque(rawCtx).takeUnretainedValue()
                    let text = detail.map { String(cString: $0) } ?? ""
                    me.appendLog("state=\(state) \(text)")
                },
                on_log: { rawCtx, level, msg in
                    guard let rawCtx, let msg else { return }
                    let me = Unmanaged<PacketTunnelProvider>.fromOpaque(rawCtx).takeUnretainedValue()
                    me.appendLog("[\(level)] \(String(cString: msg))")
                },
                protect_socket: nil,
                on_packet_out: { rawCtx, dataPtr, len in
                    guard let rawCtx, let dataPtr, len > 0 else { return }
                    let me = Unmanaged<PacketTunnelProvider>.fromOpaque(rawCtx).takeUnretainedValue()
                    let packet = Data(bytes: dataPtr, count: len)
                    let af: NSNumber = (packet.first ?? 0) >> 4 == 6 ? NSNumber(value: AF_INET6) : NSNumber(value: AF_INET)
                    me.packetFlow.writePackets([packet], withProtocols: [af])
                }
            )

            self.stateLock.lock()
            let created = configJson.withCString { saturn_client_create($0, callbacks) }
            guard let created else {
                self.stateLock.unlock()
                completionHandler(NSError(domain: "org.saturn.ios", code: 2, userInfo: [NSLocalizedDescriptionKey: "saturn_client_create failed"]))
                return
            }
            self.handle = created
            self.isRunning = true
            self.stateLock.unlock()

            saturn_client_start_packet_io(created)
            self.pumpInboundPackets()
            completionHandler(nil)
        }
    }

    private func pumpInboundPackets() {
        packetFlow.readPackets { [weak self] packets, _ in
            guard let self else { return }
            self.stateLock.lock()
            let running = self.isRunning
            let h = self.handle
            self.stateLock.unlock()
            guard running, let h else { return }

            for pkt in packets {
                pkt.withUnsafeBytes { raw in
                    if let base = raw.baseAddress?.assumingMemoryBound(to: UInt8.self) {
                        saturn_client_push_packet(h, base, pkt.count)
                    }
                }
            }
            self.pumpInboundPackets()
        }
    }

    override func stopTunnel(with reason: NEProviderStopReason, completionHandler: @escaping () -> Void) {
        stateLock.lock()
        isRunning = false
        let h = handle
        handle = nil
        stateLock.unlock()
        if let h {
            saturn_client_stop(h)
            saturn_client_destroy(h)
        }
        completionHandler()
    }

    override func sleep(completionHandler: @escaping () -> Void) {
        stateLock.lock()
        let h = handle
        stateLock.unlock()
        if let h { saturn_client_notify_sleep(h) }
        completionHandler()
    }

    override func wake() {
        stateLock.lock()
        let h = handle
        stateLock.unlock()
        if let h { saturn_client_notify_wake(h) }
    }

    override func handleAppMessage(_ messageData: Data, completionHandler: ((Data?) -> Void)?) {
        let cmd = String(data: messageData, encoding: .utf8) ?? "stats"
        if cmd == "logs" {
            stateLock.lock()
            let payload = recentLogs.joined(separator: "\n")
            stateLock.unlock()
            completionHandler?(payload.data(using: .utf8))
            return
        }

        var stats = SaturnStats()
        stateLock.lock()
        let h = handle
        stateLock.unlock()
        if let h {
            saturn_client_get_stats(h, &stats)
        }
        let dict: [String: Any] = [
            "bytes_up": stats.bytes_up,
            "bytes_down": stats.bytes_down,
            "active_streams": stats.active_streams,
            "rtt_ms": stats.rtt_ms,
            "state": stats.state,
            "transport": stats.transport == 1 ? "quic" : stats.transport == 2 ? "tcp" : ""
        ]
        completionHandler?(try? JSONSerialization.data(withJSONObject: dict))
    }

    private func appendLog(_ line: String) {
        stateLock.lock()
        recentLogs.append(line)
        if recentLogs.count > 200 {
            recentLogs.removeFirst(recentLogs.count - 200)
        }
        stateLock.unlock()
    }
}
