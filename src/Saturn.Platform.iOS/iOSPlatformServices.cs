using Saturn.Core.Platform;

namespace Saturn.Platform.iOS;

public static class iOSAppPaths
{
    public const string AppGroupIdentifier = "group.org.saturn.ui";

    public static AppPaths Create(string containerAppDataDir, string? sharedGroupDir = null)
    {
        var root = !string.IsNullOrWhiteSpace(sharedGroupDir)
            ? sharedGroupDir
            : containerAppDataDir;
        if (string.IsNullOrWhiteSpace(root))
            root = Path.Combine(Path.GetTempPath(), "Saturn");
        return new AppPaths(root, Path.Combine(root, "embedded"));
    }
}

public sealed class iOSPrivilegeService : IPrivilegeService
{
    public bool IsElevated => true;
    public bool IsElevationSupported => false;
    public string ExecutablePath => "";
    public bool RelaunchElevated(string arguments) => false;
}

public sealed class iOSStartupService : IStartupService
{
    public bool IsSupported => false;
    public bool IsEnabled() => false;
    public void SetEnabled(bool enabled) { }
}

/// <summary><c>saturn://</c> URL scheme registration via <c>CFBundleURLTypes</c> in Info.plist.</summary>
public sealed class iOSProtocolService : IUrlProtocolService
{
    public bool IsSupported => true;
    public bool IsRegistered() => true;
    public void Register() { }
    public void Unregister() { }
}

/// <summary>Status-only engine manager for the embedded Saturn static framework.</summary>
public sealed class iOSEmbeddedEngineManager : IEngineManager
{
    private readonly string _version;

    public iOSEmbeddedEngineManager(string version = "1.3.0") => _version = version;

    public string ExecutableFileName => "TrustTunnelClient.xcframework";
    public string? BundledExecutablePath => "embedded://TrustTunnelClient.xcframework";

    public EngineInfo? Find(string? configuredPath = null) =>
        new("embedded://TrustTunnelClient.xcframework", "", _version, IsBundled: true);

    public Task<EngineDownloadResult> DownloadLatestAsync(
        IProgress<(double Percent, string Status)>? progress = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The Saturn engine is embedded inside the iOS app extension.");
}

public sealed class iOSTrafficMeter : ITrafficMeter
{
    private Func<(long Rx, long Tx)>? _reader;

    public iOSTrafficMeter(Func<(long Rx, long Tx)>? reader = null) => _reader = reader;

    public void AttachReader(Func<(long Rx, long Tx)> reader) => _reader = reader;

    public AdapterCounters Read(string adapterName)
    {
        if (_reader == null) return default;
        var (rx, tx) = _reader();
        return new AdapterCounters(rx, tx);
    }
}
