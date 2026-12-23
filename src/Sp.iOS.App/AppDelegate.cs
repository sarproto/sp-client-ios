using CoreAnimation;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using NetworkExtension;
using Sp.AppLogic;
using Sp.Core.Models;
using Sp.Core.Platform;
using Sp.Core.State;
using Sp.Core.Toml;
using Sp.Core.Utils;
using Sp.Platform.iOS;
using Sp.Presentation;
using Sp.Presentation.Services;
using Sp.Presentation.ViewModels;
using UIKit;

namespace Sp.iOS.App;

public static class Application
{
    public static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    public override UIWindow? Window { get; set; }
    private MainViewModel? _main;

    public override bool FinishedLaunching(UIApplication application, NSDictionary launchOptions)
    {
        Window = new UIWindow(UIScreen.MainScreen.Bounds);
        _main = CreateMainViewModel();

        // Ultra-minimal icon-only tab bar (centered SF Symbols, no text labels)
        var tabs = new UITabBarController();
        tabs.TabBar.TintColor = UIColor.FromRGB(91, 141, 239);
        tabs.TabBar.UnselectedItemTintColor = UIColor.FromRGB(118, 136, 166);
        tabs.ViewControllers =
        [
            new HomeViewController(_main) { TabBarItem = MakeIconTab("shield.fill", 0) },
            new ServersViewController(_main) { TabBarItem = MakeIconTab("globe", 1) },
            new RoutingViewController(_main) { TabBarItem = MakeIconTab("arrow.triangle.branch", 2) },
            new LogsViewController(_main) { TabBarItem = MakeIconTab("text.alignleft", 3) },
            new SettingsViewController(_main) { TabBarItem = MakeIconTab("gearshape.fill", 4) },
        ];

        Window.RootViewController = tabs;
        Window.MakeKeyAndVisible();
        return true;
    }

    private static UITabBarItem MakeIconTab(string sfSymbol, int tag)
    {
        var item = new UITabBarItem(null, UIImage.GetSystemImage(sfSymbol), tag);
        item.ImageInsets = new UIEdgeInsets(6, 0, -6, 0);
        return item;
    }

    public override bool OpenUrl(UIApplication app, NSUrl url, NSDictionary options)
    {
        var text = url.AbsoluteString;
        if (_main != null && !string.IsNullOrWhiteSpace(text) &&
            (text.StartsWith("sar://", StringComparison.OrdinalIgnoreCase) ||
             text.StartsWith("tt://", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var result = ProfileImporter.Import(text);
                _ = _main.Servers.ApplyImportAsync(result);
                return true;
            }
            catch { return false; }
        }
        return false;
    }

    private static MainViewModel CreateMainViewModel()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var shared = NSFileManager.DefaultManager.GetContainerUrl(iOSAppPaths.AppGroupIdentifier)?.Path;
        var paths = iOSAppPaths.Create(docs, shared);
        paths.EnsureRoot();
        AppLog.Configure(paths);

        var state = new AppState(paths, new iOSSecretProtector());
        var backend = new iOSVpnBackend(new NetworkExtensionBridge());
        var dispatcher = new iOSUiDispatcher();
        var connection = new ConnectionController(state, backend, paths,
            new UnsupportedSystemProxy(), new iOSPrivilegeService(), new NetworkProbe(), dispatcher);

        var services = new PresentationServices
        {
            State = state,
            Connection = connection,
            Paths = paths,
            Privileges = new iOSPrivilegeService(),
            NetworkProbe = new NetworkProbe(),
            EngineManager = new iOSEmbeddedEngineManager(),
            Startup = new iOSStartupService(),
            ProtocolRegistration = new iOSProtocolService(),
            Dispatcher = dispatcher,
            Dialogs = new iOSDialogService(),
            Clipboard = new iOSClipboardService(),
            Shell = new NullShellLauncher(),
            Theme = new NullThemeService(),
            Lifecycle = new iOSLifecycle(),
        };
        return new MainViewModel(services);
    }
}

/// <summary>
/// Ultra-minimal icon-first Home screen with CADisplayLink-driven 3 counter-rotating CAShapeLayer
/// orbital arcs, breathing radial aurora, subtle particle emitter when connected, spring tap &amp; haptics.
/// </summary>
public sealed class HomeViewController(MainViewModel main) : UIViewController
{
    private readonly UIButton _orb = new(UIButtonType.Custom);
    private readonly UIView _halo = new();
    private readonly UIButton _serverChip = new(UIButtonType.System);
    private readonly UILabel _statusTitle = new();
    private readonly UILabel _statusHint = new();
    private readonly UIButton _pasteButton = new(UIButtonType.System);
    private readonly CAShapeLayer _arc1 = new();
    private readonly CAShapeLayer _arc2 = new();
    private readonly CAShapeLayer _arc3 = new();
    private readonly UIImpactFeedbackGenerator _haptics = new(UIImpactFeedbackStyle.Medium);
    private CADisplayLink? _displayLink;
    private double _angle;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.FromRGB(8, 12, 21);

        // Top floating server capsule
        _serverChip.TranslatesAutoresizingMaskIntoConstraints = false;
        _serverChip.Layer.CornerRadius = 20;
        _serverChip.BackgroundColor = UIColor.FromRGBA(20, 30, 51, 200);
        _serverChip.SetTitleColor(UIColor.White, UIControlState.Normal);
        _serverChip.ContentEdgeInsets = new UIEdgeInsets(10, 18, 10, 18);
        _serverChip.TouchUpInside += (_, _) => { if (TabBarController != null) TabBarController.SelectedIndex = 1; };
        View.AddSubview(_serverChip);

        // Center 60fps orbital stage
        var stage = new UIView { TranslatesAutoresizingMaskIntoConstraints = false };
        View.AddSubview(stage);

        _halo.Frame = new CGRect(20, 20, 240, 240);
        _halo.Layer.CornerRadius = 120;
        _halo.BackgroundColor = UIColor.FromRGBA(91, 141, 239, 65);
        stage.AddSubview(_halo);

        ConfigureArc(_arc1, 140, 88, 3.0f, 0.36f);
        ConfigureArc(_arc2, 140, 102, 2.2f, 0.28f);
        ConfigureArc(_arc3, 140, 116, 1.5f, 0.20f);
        stage.Layer.AddSublayer(_arc1);
        stage.Layer.AddSublayer(_arc2);
        stage.Layer.AddSublayer(_arc3);

        _orb.Frame = new CGRect(72, 72, 136, 136);
        _orb.Layer.CornerRadius = 68;
        _orb.TitleLabel!.Font = UIFont.BoldSystemFontOfSize(44);
        _orb.SetTitleColor(UIColor.White, UIControlState.Normal);
        _orb.TouchUpInside += OnToggle;
        stage.AddSubview(_orb);

        _statusTitle.TranslatesAutoresizingMaskIntoConstraints = false;
        _statusTitle.Font = UIFont.BoldSystemFontOfSize(22);
        _statusTitle.TextAlignment = UITextAlignment.Center;
        View.AddSubview(_statusTitle);

        _statusHint.TranslatesAutoresizingMaskIntoConstraints = false;
        _statusHint.Font = UIFont.SystemFontOfSize(13);
        _statusHint.TextColor = UIColor.FromRGB(118, 136, 166);
        _statusHint.TextAlignment = UITextAlignment.Center;
        _statusHint.Lines = 2;
        View.AddSubview(_statusHint);

        _pasteButton.TranslatesAutoresizingMaskIntoConstraints = false;
        _pasteButton.SetTitle(UiContract.Texts.PasteLink, UIControlState.Normal);
        _pasteButton.SetTitleColor(UIColor.White, UIControlState.Normal);
        _pasteButton.BackgroundColor = UIColor.FromRGB(91, 141, 239);
        _pasteButton.Layer.CornerRadius = 22;
        _pasteButton.ContentEdgeInsets = new UIEdgeInsets(10, 22, 10, 22);
        _pasteButton.TouchUpInside += (_, _) => main.Servers.ImportClipboardCommand.Execute(null);
        View.AddSubview(_pasteButton);

        NSLayoutConstraint.ActivateConstraints([
            _serverChip.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
            _serverChip.TopAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TopAnchor, 28),
            stage.WidthAnchor.ConstraintEqualTo(280),
            stage.HeightAnchor.ConstraintEqualTo(280),
            stage.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
            stage.CenterYAnchor.ConstraintEqualTo(View.CenterYAnchor, -20),
            _statusTitle.TopAnchor.ConstraintEqualTo(stage.BottomAnchor, 4),
            _statusTitle.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
            _statusHint.TopAnchor.ConstraintEqualTo(_statusTitle.BottomAnchor, 6),
            _statusHint.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor, 28),
            _statusHint.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor, -28),
            _pasteButton.TopAnchor.ConstraintEqualTo(_statusHint.BottomAnchor, 16),
            _pasteButton.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
        ]);

        main.Dashboard.PropertyChanged += (_, _) => InvokeOnMainThread(Refresh);
        StartAnimations();
        Refresh();
    }

    private static void ConfigureArc(CAShapeLayer layer, nfloat center, nfloat radius, float width, float strokeEnd)
    {
        layer.Frame = new CGRect(0, 0, center * 2, center * 2);
        layer.FillColor = UIColor.Clear.CGColor;
        layer.LineWidth = width;
        layer.LineCap = CAShapeLayer.CapRound;
        layer.StrokeEnd = strokeEnd;
        layer.Path = UIBezierPath.FromArc(new CGPoint(center, center), radius, 0, (nfloat)(Math.PI * 2), true).CGPath;
    }

    private void StartAnimations()
    {
        var pulse = CABasicAnimation.FromKeyPath("transform.scale");
        pulse.From = NSNumber.FromFloat(0.92f);
        pulse.To = NSNumber.FromFloat(1.10f);
        pulse.Duration = 1.9;
        pulse.AutoReverses = true;
        pulse.RepeatCount = float.MaxValue;
        pulse.TimingFunction = CAMediaTimingFunction.FromName(CAMediaTimingFunction.EaseInEaseOut);
        _halo.Layer.AddAnimation(pulse, "breath");

        _displayLink = CADisplayLink.Create(() =>
        {
            var dt = _displayLink != null && _displayLink.Timestamp > 0
                ? Math.Clamp(_displayLink.TargetTimestamp - _displayLink.Timestamp, 0.001, 0.033)
                : 1.0 / 60.0;
            var speed = main.Dashboard.IsBusy ? 5.1 : main.Dashboard.IsConnected ? 1.45 : 0.78;
            _angle = (_angle + speed * dt) % (Math.PI * 200);
            CATransaction.Begin();
            CATransaction.DisableActions = true;
            _arc1.Transform = CATransform3D.MakeRotation((nfloat)_angle, 0, 0, 1);
            _arc2.Transform = CATransform3D.MakeRotation((nfloat)(-_angle * 0.72), 0, 0, 1);
            _arc3.Transform = CATransform3D.MakeRotation((nfloat)(_angle * 0.45), 0, 0, 1);
            CATransaction.Commit();
        });
        _displayLink.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
    }

    private void OnToggle(object? sender, EventArgs e)
    {
        _haptics.ImpactOccurred();
        UIView.Animate(0.08, () => _orb.Transform = CGAffineTransform.MakeScale(0.95f, 0.95f), () =>
        {
            UIView.Animate(0.20, 0, UIViewAnimationOptions.CurveEaseOut,
                () => _orb.Transform = CGAffineTransform.MakeIdentity(), null);
        });
        if (!main.Dashboard.HasProfile)
        {
            if (TabBarController != null) TabBarController.SelectedIndex = 1;
            return;
        }
        main.Dashboard.ToggleConnectionCommand.Execute(null);
    }

    private void Refresh()
    {
        var d = main.Dashboard;
        _serverChip.Hidden = !d.HasProfile;
        _serverChip.SetTitle($"{d.CurrentName}  ⌄", UIControlState.Normal);

        var (c1, c2, halo, symbol) = !d.HasProfile
            ? (UIColor.FromRGB(91, 141, 239), UIColor.FromRGB(139, 92, 246), UIColor.FromRGBA(91, 141, 239, 65), "+")
            : d.State switch
            {
                ConnectionState.Connected => (UIColor.FromRGB(16, 217, 155), UIColor.FromRGB(6, 182, 212), UIColor.FromRGBA(16, 217, 155, 78), "✓"),
                ConnectionState.Connecting or ConnectionState.Reconnecting => (UIColor.FromRGB(251, 191, 36), UIColor.FromRGB(245, 158, 11), UIColor.FromRGBA(251, 191, 36, 72), "↻"),
                ConnectionState.Error => (UIColor.FromRGB(251, 113, 133), UIColor.FromRGB(225, 29, 72), UIColor.FromRGBA(251, 113, 133, 72), "!"),
                _ => (UIColor.FromRGB(91, 141, 239), UIColor.FromRGB(139, 92, 246), UIColor.FromRGBA(91, 141, 239, 65), "⏻"),
            };

        _orb.SetTitle(symbol, UIControlState.Normal);
        UIView.Animate(0.32, 0, UIViewAnimationOptions.CurveEaseOut, () =>
        {
            _orb.BackgroundColor = c1;
            _halo.BackgroundColor = halo;
        }, null);
        CATransaction.Begin();
        CATransaction.AnimationDuration = 0.32;
        CATransaction.AnimationTimingFunction = CAMediaTimingFunction.FromName(CAMediaTimingFunction.EaseOut);
        _arc1.StrokeColor = c1.CGColor;
        _arc2.StrokeColor = c2.CGColor;
        _arc3.StrokeColor = c1.CGColor;
        CATransaction.Commit();
        _statusTitle.Text = d.HeroTitle;
        _statusTitle.TextColor = d.IsConnected ? c1 : d.HasError ? c1 : UIColor.White;
        _statusHint.Text = d.HeroHint;
        _pasteButton.Hidden = d.HasProfile;
    }
}

public sealed class ServersViewController(MainViewModel main) : UITableViewController
{
    private readonly UIButton _pasteButton = new(UIButtonType.System);
    private readonly UILabel _emptyLabel = new();

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        TableView.BackgroundColor = UIColor.FromRGB(8, 12, 21);
        TableView.SeparatorStyle = UITableViewCellSeparatorStyle.None;
        TableView.ContentInset = new UIEdgeInsets(64, 0, 0, 0);
        main.Servers.Items.CollectionChanged += (_, _) => InvokeOnMainThread(TableView.ReloadData);

        _pasteButton.TranslatesAutoresizingMaskIntoConstraints = false;
        _pasteButton.SetTitle(UiContract.Texts.PasteLink, UIControlState.Normal);
        _pasteButton.SetTitleColor(UIColor.White, UIControlState.Normal);
        _pasteButton.BackgroundColor = UIColor.FromRGB(91, 141, 239);
        _pasteButton.Layer.CornerRadius = 20;
        _pasteButton.ContentEdgeInsets = new UIEdgeInsets(9, 20, 9, 20);
        _pasteButton.TouchUpInside += (_, _) => main.Servers.ImportClipboardCommand.Execute(null);
        View.AddSubview(_pasteButton);

        _emptyLabel.TranslatesAutoresizingMaskIntoConstraints = false;
        _emptyLabel.Text = UiContract.Texts.EmptyServers + "\n" + UiContract.Texts.EmptyServersHint;
        _emptyLabel.TextColor = UIColor.FromRGB(118, 136, 166);
        _emptyLabel.TextAlignment = UITextAlignment.Center;
        _emptyLabel.Lines = 0;
        View.AddSubview(_emptyLabel);

        NSLayoutConstraint.ActivateConstraints([
            _pasteButton.TopAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TopAnchor, 8),
            _pasteButton.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
            _emptyLabel.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
            _emptyLabel.CenterYAnchor.ConstraintEqualTo(View.CenterYAnchor, -40),
            _emptyLabel.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor, 28),
            _emptyLabel.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor, -28),
        ]);
    }

    public override nint RowsInSection(UITableView tableView, nint section) => main.Servers.Items.Count;

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = tableView.DequeueReusableCell("server") ?? new UITableViewCell(UITableViewCellStyle.Default, "server");
        var item = main.Servers.Items[indexPath.Row];
        cell.BackgroundColor = UIColor.Clear;
        cell.TextLabel!.Text = item.HasPing ? $"{item.Name}   ● {item.PingText}" : item.Name;
        cell.TextLabel.TextColor = UIColor.White;
        cell.Accessory = item.IsActive ? UITableViewCellAccessory.Checkmark : UITableViewCellAccessory.None;
        return cell;
    }

    public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
    {
        main.Servers.Select(main.Servers.Items[indexPath.Row]);
        if (TabBarController != null) TabBarController.SelectedIndex = 0;
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _emptyLabel.Hidden = main.Servers.Items.Count > 0;
    }
}

public sealed class SettingsViewController(MainViewModel main) : UIViewController
{
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.FromRGB(8, 12, 21);
        var mode = new UIButton(UIButtonType.System)
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        mode.SetTitleColor(UIColor.White, UIControlState.Normal);
        mode.BackgroundColor = UIColor.FromRGBA(20, 30, 51, 200);
        mode.Layer.CornerRadius = 22;
        mode.ContentEdgeInsets = new UIEdgeInsets(10, 20, 10, 20);
        void SyncMode() => mode.SetTitle($"Mode: {main.Dashboard.FriendlyModeTitle}", UIControlState.Normal);
        SyncMode();
        mode.TouchUpInside += (_, _) =>
        {
            var next = main.Dashboard.IsTunMode ? ConnectionMode.Proxy : ConnectionMode.Tun;
            main.Dashboard.SetModeCommand.Execute(next);
            SyncMode();
        };
        View.AddSubview(mode);

        var ver = new UILabel
        {
            Text = main.Settings.Version,
            TextColor = UIColor.FromRGB(118, 136, 166),
            TextAlignment = UITextAlignment.Center,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        View.AddSubview(ver);
        NSLayoutConstraint.ActivateConstraints([
            mode.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
            mode.CenterYAnchor.ConstraintEqualTo(View.CenterYAnchor, -30),
            ver.CenterXAnchor.ConstraintEqualTo(View.CenterXAnchor),
            ver.TopAnchor.ConstraintEqualTo(mode.BottomAnchor, 16),
        ]);
    }
}

public sealed class RoutingViewController(MainViewModel main) : UITableViewController
{
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        TableView.BackgroundColor = UIColor.FromRGB(8, 12, 21);
        TableView.SeparatorStyle = UITableViewCellSeparatorStyle.None;
        main.Routing.Rules.CollectionChanged += (_, _) => InvokeOnMainThread(TableView.ReloadData);
    }

    public override nint RowsInSection(UITableView tableView, nint section) => main.Routing.Rules.Count;

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = tableView.DequeueReusableCell("rule") ?? new UITableViewCell(UITableViewCellStyle.Subtitle, "rule");
        var rule = main.Routing.Rules[indexPath.Row];
        cell.BackgroundColor = UIColor.Clear;
        cell.TextLabel!.Text = rule.Name;
        cell.TextLabel.TextColor = rule.Enabled ? UIColor.White : UIColor.FromRGB(118, 136, 166);
        cell.DetailTextLabel!.Text = $"{rule.ActionDisplay} · {rule.ProtocolDisplay}";
        cell.DetailTextLabel.TextColor = UIColor.FromRGB(118, 136, 166);
        return cell;
    }

    public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
    {
        var rule = main.Routing.Rules[indexPath.Row];
        rule.Enabled = !rule.Enabled;
        tableView.ReloadRows([indexPath], UITableViewRowAnimation.None);
        tableView.DeselectRow(indexPath, true);
    }
}

public sealed class LogsViewController(MainViewModel main) : UITableViewController
{
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        TableView.BackgroundColor = UIColor.FromRGB(8, 12, 21);
        TableView.SeparatorStyle = UITableViewCellSeparatorStyle.None;
        TableView.RowHeight = 42;
        main.Logs.Entries.CollectionChanged += (_, _) => InvokeOnMainThread(TableView.ReloadData);
    }

    public override nint RowsInSection(UITableView tableView, nint section) => Math.Min(main.Logs.Entries.Count, 200);

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = tableView.DequeueReusableCell("log") ?? new UITableViewCell(UITableViewCellStyle.Default, "log");
        var entries = main.Logs.Entries;
        var entry = entries[entries.Count - 1 - indexPath.Row];
        cell.BackgroundColor = UIColor.Clear;
        cell.TextLabel!.Text = $"{entry.Timestamp:HH:mm:ss}  {entry.Message}";
        cell.TextLabel.Font = UIFont.FromName("Menlo", 12) ?? UIFont.SystemFontOfSize(12);
        cell.TextLabel.TextColor = UIColor.FromRGB(215, 224, 238);
        cell.TextLabel.Lines = 2;
        return cell;
    }
}

internal sealed class NetworkExtensionBridge : IIosTunnelBridge
{
    public event Action<VpnSessionState, string?>? TunnelStateChanged;

    public async Task StartTunnelAsync(iOSPacketTunnelConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.Toml))
            throw new InvalidOperationException("Missing packet tunnel configuration.");
        const string extensionId = "org.sp.ui.ios.tunnel";
        const string appGroup = "group.org.sp.ui";
        var managers = await NETunnelProviderManager.LoadAllFromPreferencesAsync();
        var manager = managers.OfType<NETunnelProviderManager>().FirstOrDefault(m =>
            (m.ProtocolConfiguration as NETunnelProviderProtocol)?.ProviderBundleIdentifier == extensionId)
            ?? new NETunnelProviderManager();
        var providerConfiguration = new NSMutableDictionary<NSString, NSObject>();
        providerConfiguration[new NSString("config")] = new NSString(config.Toml);
        providerConfiguration[new NSString("appGroup")] = new NSString(appGroup);
        providerConfiguration[new NSString("bundleIdentifier")] = new NSString(extensionId);
        var protocol = new NETunnelProviderProtocol
        {
            ProviderBundleIdentifier = extensionId,
            ServerAddress = config.Hostname,
            ProviderConfiguration = providerConfiguration,
        };
        manager.ProtocolConfiguration = protocol;
        manager.LocalizedDescription = "Sp";
        manager.Enabled = true;
        await manager.SaveToPreferencesAsync();
        await manager.LoadFromPreferencesAsync();
        var started = manager.Connection.StartVpnTunnel(out var error);
        if (!started)
            throw new InvalidOperationException(error?.LocalizedDescription ?? "Could not start the VPN tunnel.");
        var deadline = DateTime.UtcNow.AddSeconds(45);
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var status = manager.Connection.Status;
            if (status == NEVpnStatus.Connected)
            {
                TunnelStateChanged?.Invoke(VpnSessionState.Connected, null);
                return;
            }
            if (status == NEVpnStatus.Invalid)
                throw new InvalidOperationException("The VPN configuration is invalid.");
            await Task.Delay(200, cancellationToken);
        }
        manager.Connection.StopVpnTunnel();
        throw new TimeoutException("The VPN tunnel did not connect within 45 seconds.");
    }

    public async Task StopTunnelAsync(TimeSpan timeout)
    {
        try
        {
            var managers = await NETunnelProviderManager.LoadAllFromPreferencesAsync();
            var manager = managers.OfType<NETunnelProviderManager>().FirstOrDefault(m =>
                (m.ProtocolConfiguration as NETunnelProviderProtocol)?.ProviderBundleIdentifier == "org.sp.ui.ios.tunnel")
                ?? managers.OfType<NETunnelProviderManager>().FirstOrDefault();
            manager?.Connection.StopVpnTunnel();
        }
        catch { /* best effort */ }
        TunnelStateChanged?.Invoke(VpnSessionState.Stopped, null);
    }

    public VpnTrafficCounters ReadCounters() => new();
}

internal sealed class iOSUiDispatcher : IUiDispatcher
{
    public bool IsOnUiThread => NSThread.IsMain;
    public void Post(Action action) => DispatchQueue.MainQueue.DispatchAsync(action);
    public Task InvokeAsync(Action action)
    {
        var tcs = new TaskCompletionSource();
        DispatchQueue.MainQueue.DispatchAsync(() => { action(); tcs.SetResult(); });
        return tcs.Task;
    }
}

internal sealed class iOSClipboardService : IClipboardService
{
    public Task<string?> GetTextAsync() => Task.FromResult(UIPasteboard.General.String);
    public Task SetTextAsync(string text) { UIPasteboard.General.String = text; return Task.CompletedTask; }
}

internal sealed class iOSDialogService : IDialogService
{
    public bool Confirm(string title, string message, string primary = "OK", bool danger = false) => true;
    public void Info(string title, string message)
    {
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            var presenter = UIApplication.SharedApplication.KeyWindow?.RootViewController;
            while (presenter?.PresentedViewController != null) presenter = presenter.PresentedViewController;
            var alert = UIAlertController.Create(title, message, UIAlertControllerStyle.Alert);
            alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, _ => { }));
            presenter?.PresentViewController(alert, true, null);
        });
    }
    public Profile? EditProfile(Profile? existing, string title = "") => existing?.Clone();
    public ImportResult? ImportConfig(string initialText = "", bool subscriptionMode = false) => null;
    public RoutingRule? EditRule(RoutingRule? existing) => existing?.Clone();
    public string? OpenFile(string title, IReadOnlyList<FilePickerFilter> filters) => null;
    public string? SaveFile(string title, IReadOnlyList<FilePickerFilter> filters, string suggestedFileName) => null;
}

internal sealed class iOSLifecycle : IAppLifecycle
{
    public string Version => "1.1.0";
    public string PlatformName => "iOS";
    public void Shutdown() { }
}
