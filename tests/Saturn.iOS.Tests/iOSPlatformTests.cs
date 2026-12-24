using Saturn.Core.Crypto;
using Saturn.Core.Models;
using Saturn.Core.Platform;
using Saturn.Platform.iOS;
using Xunit;

namespace Saturn.iOS.Tests;

public class iOSPlatformTests
{
    private sealed class FakeIosTunnelBridge : IIosTunnelBridge
    {
        public iOSPacketTunnelConfig? LastConfig { get; private set; }
        public bool Stopped { get; private set; }
        public VpnTrafficCounters Counters { get; set; } = new() { BytesDown = 4096, BytesUp = 2048 };

        public event Action<VpnSessionState, string?>? TunnelStateChanged;

        public Task StartTunnelAsync(iOSPacketTunnelConfig config, CancellationToken cancellationToken)
        {
            LastConfig = config;
            TunnelStateChanged?.Invoke(VpnSessionState.Connected, null);
            return Task.CompletedTask;
        }

        public Task StopTunnelAsync(TimeSpan timeout)
        {
            Stopped = true;
            TunnelStateChanged?.Invoke(VpnSessionState.Stopped, null);
            return Task.CompletedTask;
        }

        public VpnTrafficCounters ReadCounters() => Counters;
    }

    [Fact]
    public void iOSSecretProtector_RoundTripsAesGcmAndReadsLegacyPlain1()
    {
        var protector = new iOSSecretProtector();
        var encrypted = protector.Protect("ios-vpn-secret");
        Assert.StartsWith(iOSSecretProtector.Prefix, encrypted);
        Assert.DoesNotContain("ios-vpn-secret", encrypted);
        Assert.Equal("ios-vpn-secret", protector.Unprotect(encrypted));

        var legacy = "plain1:" + Convert.ToBase64String("legacy-ios"u8.ToArray());
        Assert.Equal("legacy-ios", protector.Unprotect(legacy));
    }

    [Fact]
    public async Task iOSVpnBackend_BuildsPacketTunnelConfigAndDrivesLifecycle()
    {
        var bridge = new FakeIosTunnelBridge();
        var backend = new iOSVpnBackend(bridge);
        Assert.False(backend.SupportsProxyMode);
        var (priv, _) = Ed25519.GenerateKeyPair();
        var request = new VpnSessionRequest
        {
            Profile = new Profile
            {
                Name = "Helsinki",
                Endpoint = new EndpointConfig
                {
                    CustomSni = "fi.example.com",
                    Addresses = ["203.0.113.30:443"],
                    DevicePrivateKey = priv,
                    PinSha256 = new string('b', 64),
                },
            },
            Settings = new AppSettings { Mode = ConnectionMode.Tun, TunMtu = 1500 },
            Mode = ConnectionMode.Tun,
            Rules =
            [
                new RoutingRule { Name = "Direct local", Target = RuleTargetType.DomainSuffix, Value = "local.test", Action = RuleAction.Direct, Enabled = true },
            ],
            Routing = new RoutingSettings { FinalAction = RuleAction.Proxy },
        };

        await using var session = backend.CreateSession(request);
        await session.StartAsync();

        Assert.Equal(VpnSessionState.Connected, session.State);
        Assert.NotNull(bridge.LastConfig);
        Assert.Equal("general", bridge.LastConfig!.VpnMode);
        Assert.Contains("local.test", bridge.LastConfig.Exclusions);
        Assert.Equal(1400, bridge.LastConfig.Mtu);
        Assert.Contains("[listener.tun]", bridge.LastConfig.Toml);
        Assert.Contains("sni = \"fi.example.com\"", bridge.LastConfig.Toml);
        Assert.Contains("addresses = [\"203.0.113.30:443\"]", bridge.LastConfig.Toml);
        Assert.Contains("mtu = 1400", bridge.LastConfig.Toml);
        Assert.Contains("\"stealth\":true", bridge.LastConfig.ConfigJson);
        Assert.Equal(4096, session.Traffic.BytesDown);

        await session.StopAsync();
        Assert.True(bridge.Stopped);
        Assert.Equal(VpnSessionState.Stopped, session.State);
    }

    [Fact]
    public void iOSAdapters_ReportMobileCapabilities()
    {
        Assert.False(new iOSPrivilegeService().IsElevationSupported);
        Assert.False(new iOSStartupService().IsSupported);
        Assert.True(new iOSProtocolService().IsSupported);

        var engine = new iOSEmbeddedEngineManager("1.0.0").Find();
        Assert.NotNull(engine);
        Assert.True(engine!.IsBundled);
        Assert.Equal("SaturnCore.xcframework", new iOSEmbeddedEngineManager().ExecutableFileName);

        var meter = new iOSTrafficMeter(() => (900, 450));
        Assert.Equal(new AdapterCounters(900, 450), meter.Read("utun0"));

        var lowMtu = iOSPacketTunnelConfig.FromRequest(new VpnSessionRequest
        {
            Profile = new Profile { Name = "Low", Endpoint = new EndpointConfig { CustomSni = "h.test", Addresses = ["1.2.3.4:443"] } },
            Settings = new AppSettings { TunMtu = 200 },
            Mode = ConnectionMode.Tun,
            Rules = [],
            Routing = new RoutingSettings(),
        });
        Assert.Equal(576, lowMtu.Mtu);
    }
}
