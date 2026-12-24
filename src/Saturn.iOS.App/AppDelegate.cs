using CoreAnimation;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using NetworkExtension;
using Security;
using Saturn.AppLogic;
using Saturn.Core.Models;
using Saturn.Core.Platform;
using Saturn.Core.State;
using Saturn.Core.Toml;
using Saturn.Core.Utils;
using Saturn.Platform.iOS;
using Saturn.Presentation;
using Saturn.Presentation.Services;
using Saturn.Presentation.ViewModels;
using UIKit;

namespace Saturn.iOS.App;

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

        var tabs = new UITabBarController();
        tabs.TabBar.TintColor = UIColor.FromRGB(91, 141, 239);
        tabs.TabBar.UnselectedItemTintColor = UIColor.FromRGB(118, 136, 166);
        tabs.ViewControllers =
        [
            new HomeViewController(_main) { TabBarItem = MakeSaturnTab(0, UiContract.GetSection("dashboard").Title) },
            new ServersViewController(_main) { TabBarItem = MakeIconTab("globe", 1, UiContract.GetSection("servers").Title) },
            new RoutingViewController(_main) { TabBarItem = MakeIconTab("arrow.triangle.branch", 2, UiContract.GetSection("routing").Title) },
            new LogsViewController(_main) { TabBarItem = MakeIconTab("text.alignleft", 3, UiContract.GetSection("logs").Title) },
            new SettingsViewController(_main) { TabBarItem = MakeIconTab("gearshape.fill", 4, UiContract.GetSection("settings").Title) },
        ];

        Window.RootViewController = tabs;
        Window.MakeKeyAndVisible();
        return true;
    }

    private static UITabBarItem MakeSaturnTab(int tag, string accessibilityLabel)
    {
        var renderer = new UIGraphicsImageRenderer(new CGSize(24, 24));
        var img = renderer.CreateImage(ctx =>
        {
            var g = ctx.CGContext;
            g.TranslateCTM(12, 12);
            g.RotateCTM((nfloat)(-26.0 * Math.PI / 180.0));
            g.SetFillColor(UIColor.Black.CGColor);
            g.FillEllipseInRect(new CGRect(-5.2, -5.2, 10.4, 10.4));
            g.SetStrokeColor(UIColor.Black.CGColor);
            g.SetLineWidth(1.6f);
            g.StrokeEllipseInRect(new CGRect(-10.2, -2.9, 20.4, 5.8));
        }).ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
        return new UITabBarItem(null, img, tag)
        {
            AccessibilityLabel = accessibilityLabel,
            ImageInsets = new UIEdgeInsets(6, 0, -6, 0),
        };
    }

    private static UITabBarItem MakeIconTab(string sfSymbol, int tag, string accessibilityLabel)
    {
        var item = new UITabBarItem(null, UIImage.GetSystemImage(sfSymbol), tag)
        {
            AccessibilityLabel = accessibilityLabel,
            ImageInsets = new UIEdgeInsets(6, 0, -6, 0),
        };
        return item;
    }

    public override bool OpenUrl(UIApplication app, NSUrl url, NSDictionary options)
    {
        var text = url.AbsoluteString;
        if (_main != null && !string.IsNullOrWhiteSpace(text) &&
            (text.StartsWith("saturn://", StringComparison.OrdinalIgnoreCase) ||
             text.StartsWith("saturn://", StringComparison.OrdinalIgnoreCase) ||
             text.StartsWith("tt://", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var result = ProfileImporter.Import(text);
                _ = _main.Servers.ApplyImportAsync(result);
                return true;
            }
            catch (Exception ex)
            {
                new iOSDialogService().Info("Import error", Humanize.FriendlyError(ex.Message));
                return false;
            }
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

        var state = new AppState(paths, new iOSSecretProtector(new IosKeychainBridge()));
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

/// <summary>Persistent iOS Keychain bridge with safe fallback for unsigned Simulator builds.</summary>
internal sealed class IosKeychainBridge : IIosKeychainBridge
{
    private readonly Dictionary<string, string> _fallback = new();
    private readonly object _lock = new();

    public void Save(string service, string account, string accessGroup, string value)
    {
        lock (_lock)
        {
            var data = NSData.FromString(value, NSStringEncoding.UTF8);
            if (!TryUpsert(service, account, accessGroup, data) &&
                !TryUpsert(service, account, accessGroup: null, data))
            {
                _fallback[$"{accessGroup}:{service}:{account}"] = value;
            }
        }
    }

    public string? Load(string service, string account, string accessGroup)
    {
        lock (_lock)
        {
            var result = TryQuery(service, account, accessGroup) ?? TryQuery(service, account, accessGroup: null);
            if (result != null) return result;
            return _fallback.TryGetValue($"{accessGroup}:{service}:{account}", out var val) ? val : null;
        }
    }

    private static bool TryUpsert(string service, string account, string? accessGroup, NSData data)
    {
        try
        {
            var query = new SecRecord(SecKind.GenericPassword)
            {
                Service = service,
                Account = account,
            };
            if (!string.IsNullOrEmpty(accessGroup)) query.AccessGroup = accessGroup;

            SecKeyChain.QueryAsData(query, false, out var status);
            if (status == SecStatusCode.Success)
            {
                var attrs = new SecRecord(SecKind.GenericPassword) { ValueData = data };
                return SecKeyChain.Update(query, attrs) == SecStatusCode.Success;
            }

            query.ValueData = data;
            query.Accessible = SecAccessible.AfterFirstUnlockThisDeviceOnly;
            return SecKeyChain.Add(query) == SecStatusCode.Success;
        }
        catch
        {
            return false;
        }
    }

    private static string? TryQuery(string service, string account, string? accessGroup)
    {
        try
        {
            var query = new SecRecord(SecKind.GenericPassword)
            {
                Service = service,
                Account = account,
            };
            if (!string.IsNullOrEmpty(accessGroup)) query.AccessGroup = accessGroup;

            var data = SecKeyChain.QueryAsData(query, false, out var status);
            if (status == SecStatusCode.Success && data != null)
                return NSString.FromData(data, NSStringEncoding.UTF8)?.ToString();
        }
        catch
        {
            // unsigned Simulator without keychain entitlements falls through
        }
        return null;
    }
}

/// <summary>
/// Minimal icon-first Home screen with CADisplayLink-driven orbital arcs,
/// breathing halo, spring tap, haptics, and VoiceOver labels.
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
    private NSObject? _bgObserver;
    private NSObject? _fgObserver;
    private double _angle;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        ApplyTheme();

        _serverChip.TranslatesAutoresizingMaskIntoConstraints = false;
        _serverChip.Layer.CornerRadius = 20;
        _serverChip.SetTitleColor(UIColor.White, UIControlState.Normal);
        _serverChip.ContentEdgeInsets = new UIEdgeInsets(10, 18, 10, 18);
        _serverChip.AccessibilityLabel = "Select server";
        _serverChip.TouchUpInside += (_, _) => { if (TabBarController != null) TabBarController.SelectedIndex = 1; };
        View!.AddSubview(_serverChip);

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
        _orb.AccessibilityLabel = main.Dashboard.FriendlyConnectLabel;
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
        main.Settings.PropertyChanged += (_, _) => InvokeOnMainThread(ApplyTheme);
        StartAnimations();
        _bgObserver = NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.DidEnterBackgroundNotification, _ =>
        {
            if (_displayLink != null) _displayLink.Paused = true;
        });
        _fgObserver = NSNotificationCenter.DefaultCenter.AddObserver(UIApplication.WillEnterForegroundNotification, _ =>
        {
            if (_displayLink != null) _displayLink.Paused = false;
        });
        Refresh();
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        ApplyTheme();
        if (_displayLink != null) _displayLink.Paused = false;
    }

    public override void ViewWillDisappear(bool animated)
    {
        base.ViewWillDisappear(animated);
        if (_displayLink != null) _displayLink.Paused = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _displayLink?.Invalidate();
            _displayLink?.Dispose();
            _displayLink = null;
            if (_bgObserver != null) NSNotificationCenter.DefaultCenter.RemoveObserver(_bgObserver);
            if (_fgObserver != null) NSNotificationCenter.DefaultCenter.RemoveObserver(_fgObserver);
            _bgObserver = null;
            _fgObserver = null;
        }
        base.Dispose(disposing);
    }

    private void ApplyTheme()
    {
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
        View!.BackgroundColor = dark ? UIColor.FromRGB(8, 12, 21) : UIColor.FromRGB(238, 243, 251);
        _serverChip.BackgroundColor = dark ? UIColor.FromRGBA(20, 30, 51, 200) : UIColor.FromRGBA(255, 255, 255, 230);
        _serverChip.SetTitleColor(dark ? UIColor.White : UIColor.FromRGB(14, 25, 45), UIControlState.Normal);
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
        pulse.RemovedOnCompletion = false;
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
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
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
        _orb.AccessibilityLabel = d.FriendlyConnectLabel;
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
        _statusTitle.TextColor = d.IsConnected || d.HasError
            ? c1
            : (dark ? UIColor.White : UIColor.FromRGB(14, 25, 45));
        _statusHint.Text = d.HeroHint;
        _pasteButton.Hidden = d.HasProfile;
    }
}

public sealed class ServersViewController(MainViewModel main) : UITableViewController
{
    private readonly UILabel _emptyLabel = new();

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        TableView.SeparatorStyle = UITableViewCellSeparatorStyle.None;

        var header = new UIView(new CGRect(0, 0, View!.Bounds.Width, 68));
        var pasteButton = new UIButton(UIButtonType.System)
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        pasteButton.SetTitle(UiContract.Texts.PasteLink, UIControlState.Normal);
        pasteButton.SetTitleColor(UIColor.White, UIControlState.Normal);
        pasteButton.BackgroundColor = UIColor.FromRGB(91, 141, 239);
        pasteButton.Layer.CornerRadius = 20;
        pasteButton.ContentEdgeInsets = new UIEdgeInsets(9, 20, 9, 20);
        pasteButton.TouchUpInside += (_, _) => main.Servers.ImportClipboardCommand.Execute(null);
        header.AddSubview(pasteButton);
        NSLayoutConstraint.ActivateConstraints([
            pasteButton.CenterXAnchor.ConstraintEqualTo(header.CenterXAnchor),
            pasteButton.CenterYAnchor.ConstraintEqualTo(header.CenterYAnchor),
        ]);
        TableView.TableHeaderView = header;

        _emptyLabel.Text = UiContract.Texts.EmptyServers + "\n" + UiContract.Texts.EmptyServersHint;
        _emptyLabel.TextColor = UIColor.FromRGB(118, 136, 166);
        _emptyLabel.TextAlignment = UITextAlignment.Center;
        _emptyLabel.Lines = 0;
        TableView.BackgroundView = _emptyLabel;

        main.Servers.Items.CollectionChanged += (_, _) => InvokeOnMainThread(() =>
        {
            _emptyLabel.Hidden = main.Servers.Items.Count > 0;
            TableView.ReloadData();
        });
        ApplyTheme();
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        ApplyTheme();
        _emptyLabel.Hidden = main.Servers.Items.Count > 0;
    }

    private void ApplyTheme()
    {
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
        TableView.BackgroundColor = dark ? UIColor.FromRGB(8, 12, 21) : UIColor.FromRGB(238, 243, 251);
        TableView.ReloadData();
    }

    public override nint RowsInSection(UITableView tableView, nint section) => main.Servers.Items.Count;

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = tableView.DequeueReusableCell("server") ?? new UITableViewCell(UITableViewCellStyle.Default, "server");
        var item = main.Servers.Items[indexPath.Row];
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
        cell.BackgroundColor = UIColor.Clear;
        cell.TextLabel!.Text = item.HasPing ? $"{item.Name}   ● {item.PingText}" : item.Name;
        cell.TextLabel.TextColor = dark ? UIColor.White : UIColor.FromRGB(14, 25, 45);
        cell.Accessory = item.IsActive ? UITableViewCellAccessory.Checkmark : UITableViewCellAccessory.None;
        return cell;
    }

    public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
    {
        main.Servers.Select(main.Servers.Items[indexPath.Row]);
        if (TabBarController != null) TabBarController.SelectedIndex = 0;
    }

    public override bool CanEditRow(UITableView tableView, NSIndexPath indexPath) => true;

    public override void CommitEditingStyle(UITableView tableView, UITableViewCellEditingStyle editingStyle, NSIndexPath indexPath)
    {
        if (editingStyle == UITableViewCellEditingStyle.Delete && indexPath.Row < main.Servers.Items.Count)
        {
            var item = main.Servers.Items[indexPath.Row];
            main.Servers.DeleteCommand.Execute(item);
        }
    }
}

public sealed class SettingsViewController(MainViewModel main) : UIViewController
{
    private readonly UIButton _themeBtn = new(UIButtonType.System);
    private readonly UIButton _killBtn = new(UIButtonType.System);
    private readonly UILabel _engineLabel = new();
    private readonly UILabel _versionLabel = new();

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();

        var stack = new UIStackView
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 14,
            Alignment = UIStackViewAlignment.Fill,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };

        ConfigureButton(_themeBtn, () =>
        {
            var nextDark = main.Settings.ThemeIndex == (int)AppTheme.Light;
            main.Settings.ThemeIndex = nextDark ? (int)AppTheme.Dark : (int)AppTheme.Light;
            ApplyTheme();
        });
        ConfigureButton(_killBtn, () =>
        {
            main.Settings.KillSwitch = !main.Settings.KillSwitch;
            ApplyTheme();
        });

        _engineLabel.TextColor = UIColor.FromRGB(118, 136, 166);
        _engineLabel.TextAlignment = UITextAlignment.Center;
        _engineLabel.Font = UIFont.SystemFontOfSize(12);
        _engineLabel.Text = $"Engine: TrustTunnelClient.xcframework {main.Settings.EngineVersion}";

        _versionLabel.TextColor = UIColor.FromRGB(118, 136, 166);
        _versionLabel.TextAlignment = UITextAlignment.Center;
        _versionLabel.Font = UIFont.SystemFontOfSize(12);
        _versionLabel.Text = main.Settings.Version;

        stack.AddArrangedSubview(_themeBtn);
        stack.AddArrangedSubview(_killBtn);
        stack.AddArrangedSubview(_engineLabel);
        stack.AddArrangedSubview(_versionLabel);
        View!.AddSubview(stack);

        NSLayoutConstraint.ActivateConstraints([
            stack.CenterYAnchor.ConstraintEqualTo(View.CenterYAnchor),
            stack.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor, 28),
            stack.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor, -28),
        ]);

        ApplyTheme();
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        ApplyTheme();
    }

    private static void ConfigureButton(UIButton button, Action onClick)
    {
        button.Layer.CornerRadius = 20;
        button.ContentEdgeInsets = new UIEdgeInsets(14, 20, 14, 20);
        button.TouchUpInside += (_, _) => onClick();
    }

    private void ApplyTheme()
    {
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
        View!.BackgroundColor = dark ? UIColor.FromRGB(8, 12, 21) : UIColor.FromRGB(238, 243, 251);
        var cardBg = dark ? UIColor.FromRGBA(20, 30, 51, 200) : UIColor.White;
        var fg = dark ? UIColor.White : UIColor.FromRGB(14, 25, 45);
        _themeBtn.BackgroundColor = cardBg;
        _themeBtn.SetTitleColor(fg, UIControlState.Normal);
        _themeBtn.SetTitle(dark ? "☀  Light theme" : "🌙  Dark theme", UIControlState.Normal);
        _killBtn.BackgroundColor = cardBg;
        _killBtn.SetTitleColor(fg, UIControlState.Normal);
        _killBtn.SetTitle($"Kill switch: {(main.Settings.KillSwitch ? "On" : "Off")}", UIControlState.Normal);
    }
}

public sealed class RoutingViewController(MainViewModel main) : UITableViewController
{
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        TableView.SeparatorStyle = UITableViewCellSeparatorStyle.None;
        main.Routing.Rules.CollectionChanged += (_, _) => InvokeOnMainThread(TableView.ReloadData);
        ApplyTheme();
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
        TableView.BackgroundColor = dark ? UIColor.FromRGB(8, 12, 21) : UIColor.FromRGB(238, 243, 251);
        TableView.ReloadData();
    }

    public override nint RowsInSection(UITableView tableView, nint section) => main.Routing.Rules.Count;

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = tableView.DequeueReusableCell("rule") ?? new UITableViewCell(UITableViewCellStyle.Subtitle, "rule");
        var rule = main.Routing.Rules[indexPath.Row];
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
        cell.BackgroundColor = UIColor.Clear;
        cell.TextLabel!.Text = rule.Name;
        cell.TextLabel.TextColor = rule.Enabled
            ? (dark ? UIColor.White : UIColor.FromRGB(14, 25, 45))
            : UIColor.FromRGB(118, 136, 166);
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
        TableView.SeparatorStyle = UITableViewCellSeparatorStyle.None;
        TableView.RowHeight = 42;
        main.Logs.Entries.CollectionChanged += (_, _) => InvokeOnMainThread(TableView.ReloadData);
        ApplyTheme();
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
        TableView.BackgroundColor = dark ? UIColor.FromRGB(8, 12, 21) : UIColor.FromRGB(238, 243, 251);
        TableView.ReloadData();
    }

    public override nint RowsInSection(UITableView tableView, nint section) => Math.Min(main.Logs.Entries.Count, 200);

    public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
    {
        var cell = tableView.DequeueReusableCell("log") ?? new UITableViewCell(UITableViewCellStyle.Default, "log");
        var entries = main.Logs.Entries;
        var entry = entries[entries.Count - 1 - indexPath.Row];
        var dark = main.Settings.ThemeIndex != (int)AppTheme.Light;
        cell.BackgroundColor = UIColor.Clear;
        cell.TextLabel!.Text = $"{entry.Timestamp:HH:mm:ss}  {entry.Message}";
        cell.TextLabel.Font = UIFont.FromName("Menlo", 12) ?? UIFont.SystemFontOfSize(12);
        cell.TextLabel.TextColor = dark ? UIColor.FromRGB(215, 224, 238) : UIColor.FromRGB(31, 42, 60);
        cell.TextLabel.Lines = 2;
        return cell;
    }
}

internal sealed class NetworkExtensionBridge : IIosTunnelBridge
{
    private const string ExtensionId = "org.saturn.ui.ios.tunnel";
    private NSObject? _statusObserver;
    public event Action<VpnSessionState, string?>? TunnelStateChanged;

    private void AttachStatusObserver(NEVpnConnection connection)
    {
        if (_statusObserver != null)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(_statusObserver);
            _statusObserver = null;
        }
        _statusObserver = NSNotificationCenter.DefaultCenter.AddObserver(
            NEVpnConnection.StatusDidChangeNotification,
            _ =>
            {
                var mapped = connection.Status switch
                {
                    NEVpnStatus.Connected => VpnSessionState.Connected,
                    NEVpnStatus.Connecting => VpnSessionState.Connecting,
                    NEVpnStatus.Reasserting => VpnSessionState.Recovering,
                    NEVpnStatus.Disconnecting => VpnSessionState.Stopping,
                    NEVpnStatus.Invalid => VpnSessionState.Failed,
                    _ => VpnSessionState.Stopped,
                };
                TunnelStateChanged?.Invoke(mapped, mapped == VpnSessionState.Failed ? "The VPN configuration is invalid." : null);
            },
            connection);
    }

    public async Task StartTunnelAsync(iOSPacketTunnelConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.Toml))
            throw new InvalidOperationException("Missing packet tunnel configuration.");
        var managers = await NETunnelProviderManager.LoadAllFromPreferencesAsync();
        var manager = managers.OfType<NETunnelProviderManager>().FirstOrDefault(m =>
            (m.ProtocolConfiguration as NETunnelProviderProtocol)?.ProviderBundleIdentifier == ExtensionId)
            ?? new NETunnelProviderManager();
        var providerConfiguration = new NSDictionary<NSString, NSObject>(
            new NSString[] { new NSString("config"), new NSString("appGroup"), new NSString("bundleIdentifier") },
            new NSObject[] { new NSString(config.Toml), new NSString(iOSAppPaths.AppGroupIdentifier), new NSString(ExtensionId) });
        var protocol = new NETunnelProviderProtocol
        {
            ProviderBundleIdentifier = ExtensionId,
            ServerAddress = config.Hostname,
            ProviderConfiguration = providerConfiguration,
        };
        manager.ProtocolConfiguration = protocol;
        manager.LocalizedDescription = "Saturn";
        manager.Enabled = true;
        if (config.KillSwitch)
        {
            manager.OnDemandEnabled = true;
            manager.OnDemandRules = [new NEOnDemandRuleConnect()];
        }
        else
        {
            manager.OnDemandEnabled = false;
            manager.OnDemandRules = [];
        }
        await manager.SaveToPreferencesAsync();
        await manager.LoadFromPreferencesAsync();
        AttachStatusObserver(manager.Connection);

        var started = manager.Connection.StartVpnTunnel(out var error);
        if (!started)
            throw new InvalidOperationException(error?.LocalizedDescription ?? "Could not start the VPN tunnel.");

        var sawConnecting = manager.Connection.Status == NEVpnStatus.Connecting;
        var deadline = DateTime.UtcNow.AddSeconds(45);
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var status = manager.Connection.Status;
            if (status == NEVpnStatus.Connecting || status == NEVpnStatus.Reasserting)
                sawConnecting = true;
            if (status == NEVpnStatus.Connected)
            {
                TunnelStateChanged?.Invoke(VpnSessionState.Connected, null);
                return;
            }
            if (status == NEVpnStatus.Invalid)
                throw new InvalidOperationException("The VPN configuration is invalid.");
            if (sawConnecting && status == NEVpnStatus.Disconnected)
                throw new InvalidOperationException("The VPN tunnel disconnected before establishing.");
            await Task.Delay(150, cancellationToken);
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
                (m.ProtocolConfiguration as NETunnelProviderProtocol)?.ProviderBundleIdentifier == ExtensionId)
                ?? managers.OfType<NETunnelProviderManager>().FirstOrDefault();
            if (manager != null)
            {
                manager.Connection.StopVpnTunnel();
                var deadline = DateTime.UtcNow + timeout;
                while (DateTime.UtcNow < deadline)
                {
                    var st = manager.Connection.Status;
                    if (st is NEVpnStatus.Disconnected or NEVpnStatus.Invalid) break;
                    await Task.Delay(100);
                }
            }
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
    private static UIViewController? FindTopPresenter()
    {
        var window = UIApplication.SharedApplication.ConnectedScenes
            .OfType<UIWindowScene>()
            .SelectMany(scene => scene.Windows)
            .FirstOrDefault(w => w.IsKeyWindow);
        var presenter = window?.RootViewController;
        while (presenter?.PresentedViewController != null)
            presenter = presenter.PresentedViewController;
        return presenter;
    }

    public bool Confirm(string title, string message, string primary = "OK", bool danger = false)
    {
        AppLog.Warn("ui", $"Synchronous confirm dialog skipped on iOS: {title} — {message}");
        return false;
    }

    public void Info(string title, string message)
    {
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            var presenter = FindTopPresenter();
            if (presenter == null) return;
            var alert = UIAlertController.Create(title, message, UIAlertControllerStyle.Alert);
            alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, _ => { }));
            presenter.PresentViewController(alert, true, null);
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
    public string Version =>
        NSBundle.MainBundle.ObjectForInfoDictionary("CFBundleShortVersionString")?.ToString() ?? "2.0.0";
    public string PlatformName => "iOS";
    public void Shutdown() { }
}
