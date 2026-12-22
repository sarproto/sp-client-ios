import NetworkExtension

/// NEPacketTunnelProvider extension host for the embedded TrustTunnel Rust/C library.
final class PacketTunnelProvider: NEPacketTunnelProvider {
    override func startTunnel(options: [String : NSObject]?, completionHandler: @escaping (Error?) -> Void) {
        guard let config = (protocolConfiguration as? NETunnelProviderProtocol)?
                .providerConfiguration?["configJson"] as? String else {
            completionHandler(NSError(domain: "org.trusttunnel.ui.ios.tunnel", code: 1))
            return
        }
        let settings = NEPacketTunnelNetworkSettings(tunnelRemoteAddress: "127.0.0.1")
        settings.mtu = 1280
        setTunnelNetworkSettings(settings) { error in
            if let error {
                completionHandler(error)
                return
            }
            // Start embedded TrustTunnelEngine.xcframework with `config` and `self.packetFlow`.
            _ = config
            completionHandler(nil)
        }
    }

    override func stopTunnel(with reason: NEProviderStopReason, completionHandler: @escaping () -> Void) {
        completionHandler()
    }
}
