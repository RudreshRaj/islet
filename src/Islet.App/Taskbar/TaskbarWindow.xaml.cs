using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Islet.Core.Taskbar;
using ManagedShell;
using ManagedShell.Common.Helpers;
using ManagedShell.ShellFolders;
using ManagedShell.WindowsTasks;
using ManagedShell.WindowsTray;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.System.Power;
using TrayIcon = ManagedShell.WindowsTray.NotifyIcon;

namespace Islet.App.Taskbar;

internal sealed partial class TaskbarWindow : System.Windows.Window
{
    private static readonly string PinnedFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

    private readonly ShellManager _shell;
    private readonly Action _openSettings;
    private readonly Action _openNotifications;
    private readonly Action _useWindowsTaskbar;
    private readonly ObservableCollection<TaskButton> _buttons = [];
    private readonly Dictionary<string, (PinnedApp Pin, ShellItem Item)> _pins = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PinnedApp> _windowsPins = [];
    private readonly Dictionary<string, string> _pinAppIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _screenDevice;
    private bool _perMonitor;
    private DispatcherTimer? _monitorWatch;
    private string _monitorSignature = "";
    private readonly DispatcherTimer _rebuild;
    private readonly DispatcherTimer _clock;
    private readonly FileSystemWatcher? _pinWatcher;
    private readonly HashSet<string> _promoted;
    private ListCollectionView? _visibleIcons;
    private ListCollectionView? _hiddenIcons;
    private TaskClick? _pressed;

    private ObservableCollection<ApplicationWindow> Windows => (ObservableCollection<ApplicationWindow>)_shell.Tasks.GroupedWindows.SourceCollection;

    // screenDevice is null for the main display's bar, which also carries the tray, quick settings and the bell.
    public TaskbarWindow(ShellManager shell, bool autoHide, string? screenDevice, bool perMonitor, Action openSettings, Action useWindowsTaskbar, Action openNotifications)
    {
        _shell = shell;
        _screenDevice = screenDevice;
        _openSettings = openSettings;
        _openNotifications = openNotifications;
        _useWindowsTaskbar = useWindowsTaskbar;
        _promoted = PromotedTrayPaths();
        AutoHides = autoHide;
        InitializeComponent();
        new System.Windows.Interop.WindowInteropHelper(this).Owner = _glass.Handle;
        Tasks.ItemsSource = _buttons;
        _autoHide = new DispatcherTimer(TimeSpan.FromMilliseconds(80), DispatcherPriority.Background, (_, _) => OnAutoHideTick(), Dispatcher) { IsEnabled = autoHide };

        _rebuild = new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (_, _) => Rebuild(), Dispatcher) { IsEnabled = false };
        _clock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Tick(), Dispatcher);
        Tick();

        LoadPins();
        if (Directory.Exists(PinnedFolder))
        {
            _pinWatcher = new FileSystemWatcher(PinnedFolder, "*.lnk") { EnableRaisingEvents = true };
            _pinWatcher.Created += (_, _) => Dispatcher.BeginInvoke(ReloadPins);
            _pinWatcher.Deleted += (_, _) => Dispatcher.BeginInvoke(ReloadPins);
            _pinWatcher.Renamed += (_, _) => Dispatcher.BeginInvoke(ReloadPins);
        }

        Windows.CollectionChanged += OnWindowsChanged;
        foreach (var window in Windows)
            window.PropertyChanged += OnWindowChanged;
        if (IsPrimary)
            SetupTray();
        else
        {
            foreach (var element in new UIElement[] { TrayDivider, OverflowButton, VisibleIcons, QuickButton, BellButton })
                element.Visibility = Visibility.Collapsed;
        }
        InitFlyouts();
        InitPreviews();
        InitReorder();
        InitJumpList();
        TaskbarLayoutStore.Changed += ReloadPins;
        SetPerMonitor(perMonitor);
        Rebuild();

        ContextMenu = BarMenu();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        InitPlacement();
        // Developer switch for checking flyouts visually without clicking: ISLET_OPEN_FLYOUT=quick, wifi or calendar.
        if (Environment.GetEnvironmentVariable("ISLET_OPEN_FLYOUT") is { } flyout)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (flyout == "calendar")
                    OnClock(this, new RoutedEventArgs());
                else
                    OnQuickSettings(this, new RoutedEventArgs());
                if (flyout == "wifi")
                {
                    QuickMain.Visibility = Visibility.Collapsed;
                    WifiPanel.Visibility = Visibility.Visible;
                    _ = LoadWifiAsync();
                }
            }, DispatcherPriority.Loaded);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        DisposePlacement();
        DisposeFlyouts();
        ReleaseThumbnails();
        _clock.Stop();
        _rebuild.Stop();
        _monitorWatch?.Stop();
        TaskbarLayoutStore.Changed -= ReloadPins;
        _pinWatcher?.Dispose();
        Windows.CollectionChanged -= OnWindowsChanged;
        foreach (var window in Windows)
            window.PropertyChanged -= OnWindowChanged;
        foreach (var (_, item) in _pins.Values)
            item.Dispose();
    }

    private ContextMenu BarMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(MenuItem(Strings.Taskbar_ShowDesktop, ToggleDesktop));
        menu.Items.Add(MenuItem(Strings.Taskbar_TaskManager, ShellHelper.StartTaskManager));
        menu.Items.Add(MenuItem(Strings.Taskbar_Settings, _openSettings));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItem(Strings.Taskbar_UseWindowsTaskbar, _useWindowsTaskbar));
        return menu;
    }

    private static MenuItem MenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    // Pinned apps

    public bool IsPrimary => _screenDevice is null;

    public string? ScreenDevice => _screenDevice;

    private System.Windows.Forms.Screen ThisScreen =>
        _screenDevice is null ? System.Windows.Forms.Screen.PrimaryScreen!
        : System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == _screenDevice) ?? System.Windows.Forms.Screen.PrimaryScreen!;

    // With a bar on every display, each one lists only the windows on its own display. Windows moving between
    // displays raise no task event, so a light poll notices them.
    public void SetPerMonitor(bool perMonitor)
    {
        _perMonitor = perMonitor;
        _monitorWatch?.Stop();
        _monitorWatch = perMonitor
            ? new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => WatchMonitors(), Dispatcher)
            : null;
        ScheduleRebuild();
    }

    private void WatchMonitors()
    {
        var signature = string.Join(',', Windows.Where(w => w.ShowInTaskbar && OnThisScreen(w.Handle)).Select(w => w.Handle));
        if (signature == _monitorSignature)
            return;
        _monitorSignature = signature;
        ScheduleRebuild();
    }

    private bool OnThisScreen(nint handle) =>
        System.Windows.Forms.Screen.FromHandle(handle).DeviceName == ThisScreen.DeviceName;

    private void LoadPins()
    {
        foreach (var pin in TaskbarLayoutStore.Current.Pins)
        {
            if (!_pins.ContainsKey(pin.LinkPath))
                _pins[pin.LinkPath] = (pin, new ShellItem(pin.LinkPath));
        }
        if (!Directory.Exists(PinnedFolder))
            return;
        var links = Directory.EnumerateFiles(PinnedFolder, "*.lnk").ToDictionary(l => Path.GetFileNameWithoutExtension(l)!, StringComparer.OrdinalIgnoreCase);
        using var taskband = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband");
        foreach (var name in TaskbarModel.OrderPins(links.Keys, taskband?.GetValue("Favorites") as byte[]))
        {
            var link = links[name];
            var target = ShellLinkHelper.GetLinkTarget(IntPtr.Zero, link);
            var pin = new PinnedApp(Path.GetFileNameWithoutExtension(link), link, string.IsNullOrEmpty(target) ? null : target);
            _pins[link] = (pin, new ShellItem(link));
            _windowsPins.Add(pin);
            if (JumpLists.ForShortcut(link) is { } appId)
                _pinAppIds[link] = appId;
        }
    }

    private void ReloadPins()
    {
        foreach (var (_, item) in _pins.Values)
            item.Dispose();
        _pins.Clear();
        _windowsPins.Clear();
        _pinAppIds.Clear();
        LoadPins();
        Rebuild();
    }

    // Running windows

    private void OnWindowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (ApplicationWindow window in e.NewItems ?? Array.Empty<ApplicationWindow>())
            window.PropertyChanged += OnWindowChanged;
        foreach (ApplicationWindow window in e.OldItems ?? Array.Empty<ApplicationWindow>())
            window.PropertyChanged -= OnWindowChanged;
        ScheduleRebuild();
    }

    private void OnWindowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ApplicationWindow.State) or nameof(ApplicationWindow.Icon) or nameof(ApplicationWindow.Title)
            or nameof(ApplicationWindow.ShowInTaskbar) or nameof(ApplicationWindow.OverlayIcon))
            ScheduleRebuild();
    }

    private void ScheduleRebuild()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(ScheduleRebuild);
            return;
        }
        _rebuild.Stop();
        _rebuild.Start();
    }

    private void Rebuild()
    {
        _rebuild.Stop();
        if (_dragging)
            return;
        var windows = Windows.Where(w => w.ShowInTaskbar && (!_perMonitor || OnThisScreen(w.Handle))).ToList();
        var byHandle = windows.ToDictionary(w => (nint)w.Handle);
        var open = windows.Select(w => new OpenWindow(w.Handle, TaskbarModel.AppKey(w.WinFileName, w.IsUWP ? w.AppUserModelID : null),
            w.State == ApplicationWindow.WindowState.Active));
        var layout = TaskbarLayoutStore.Current;
        var pins = TaskbarModel.ApplyPins(_windowsPins, layout).Where(p => _pins.ContainsKey(p.LinkPath));
        var entries = TaskbarModel.ApplyOrder(TaskbarModel.Build(pins, open), layout.Order);

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var first = entry.Windows.Count > 0 ? byHandle[entry.Windows[0].Handle] : null;
            var icon = entry.Pin is { } pin ? _pins[pin.LinkPath].Item.LargeIcon : first?.Icon;
            var title = first?.Title is { Length: > 0 } t ? t : entry.Pin?.Name ?? "";
            var overlay = entry.Windows.Select(w => byHandle[w.Handle].OverlayIcon).FirstOrDefault(o => o is not null);
            var existing = _buttons.Skip(i).FirstOrDefault(b => b.Entry.Key == entry.Key);
            if (existing is null)
                _buttons.Insert(i, new TaskButton(entry, icon, title, overlay));
            else
            {
                var at = _buttons.IndexOf(existing);
                if (at != i)
                    _buttons.Move(at, i);
                existing.Update(entry, icon, title, overlay);
            }
        }
        while (_buttons.Count > entries.Count)
            _buttons.RemoveAt(_buttons.Count - 1);
    }

    private static TaskButton? ButtonOf(object sender) => (sender as FrameworkElement)?.DataContext as TaskButton;

    // The click itself activates this bar and so deactivates the app; decide from the state at press time.
    private void OnTaskPress(object sender, MouseButtonEventArgs e)
    {
        _pressed = ButtonOf(sender) is { } button ? TaskbarModel.Click(button.Entry) : null;
        if (ButtonOf(sender) is { } pressed)
            BeginDragCandidate(pressed, e);
    }

    private void OnTaskClick(object sender, RoutedEventArgs e)
    {
        if (ButtonOf(sender) is not { } button)
            return;
        ClosePreview();
        var click = _pressed ?? TaskbarModel.Click(button.Entry);
        _pressed = null;
        switch (click.Kind)
        {
            case TaskClickKind.Launch:
                Launch(button.Entry);
                break;
            case TaskClickKind.Minimize:
                FindWindow(click.Handle)?.Minimize();
                break;
            case TaskClickKind.Activate:
                FindWindow(click.Handle)?.BringToFront();
                break;
        }
    }

    private void OnTaskMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && ButtonOf(sender) is { } button)
            Launch(button.Entry);
    }

    private ApplicationWindow? FindWindow(nint handle) =>
        Windows.FirstOrDefault(w => (nint)w.Handle == handle);

    private void Launch(TaskbarEntry entry)
    {
        if (entry.Pin is { } pin)
        {
            ShellHelper.StartProcess(pin.LinkPath);
            return;
        }
        if (entry.Windows.Count > 0 && FindWindow(entry.Windows[0].Handle) is { } window)
            ShellHelper.StartProcess(window.IsUWP ? "appx:" + window.AppUserModelID : window.WinFileName);
    }

    // Tray icons: the ones the user promoted in Windows' own settings stay on the bar, the rest go in the overflow.

    private void SetupTray()
    {
        var area = _shell.NotificationArea;
        _visibleIcons = new ListCollectionView(area.TrayIcons) { Filter = o => Placement((TrayIcon)o) == TrayPlacement.Bar };
        _hiddenIcons = new ListCollectionView(area.TrayIcons) { Filter = o => Placement((TrayIcon)o) == TrayPlacement.Overflow };
        VisibleIcons.ItemsSource = _visibleIcons;
        HiddenIcons.ItemsSource = _hiddenIcons;
        area.TrayIcons.CollectionChanged += (_, _) => Dispatcher.BeginInvoke(UpdateOverflowButton);
        UpdateOverflowButton();
    }

    private enum TrayPlacement
    {
        None,
        Bar,
        Overflow,
    }

    // Network, volume and battery are drawn by our quick-settings button; in-use indicators stay visible.
    private static readonly HashSet<Guid> CoveredSystemIcons = [.. new[] { NotificationArea.NETWORK_GUID, NotificationArea.VOLUME_GUID, NotificationArea.POWER_GUID }.Select(Guid.Parse)];
    private static readonly HashSet<Guid> IndicatorIcons = [.. new[] { NotificationArea.MICROPHONE_GUID, NotificationArea.LOCATION_GUID, NotificationArea.UPDATE_GUID, NotificationArea.MEETNOW_GUID }.Select(Guid.Parse)];

    private TrayPlacement Placement(TrayIcon icon) =>
        icon.IsHidden || CoveredSystemIcons.Contains(icon.GUID) ? TrayPlacement.None
        : IndicatorIcons.Contains(icon.GUID) || (!string.IsNullOrEmpty(icon.Path) && _promoted.Contains(icon.Path)) ? TrayPlacement.Bar
        : TrayPlacement.Overflow;

    private void UpdateOverflowButton() =>
        OverflowButton.Visibility = _hiddenIcons?.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    private static HashSet<string> PromotedTrayPaths()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
        if (root is null)
            return paths;
        foreach (var name in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(name);
            if (key?.GetValue("IsPromoted") is 1 && key.GetValue("ExecutablePath") is string path)
                paths.Add(Environment.ExpandEnvironmentVariables(path));
        }
        return paths;
    }

    private void OnOverflow(object sender, RoutedEventArgs e) => Overflow.IsOpen = !Overflow.IsOpen;

    private static TrayIcon? IconOf(object sender) => (sender as FrameworkElement)?.DataContext as TrayIcon;

    private static int DoubleClickTime => (int)PInvoke.GetDoubleClickTime();

    private void OnTrayDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ChangedButton != MouseButton.Left)
            IconOf(sender)?.IconMouseDown(e.ChangedButton, MouseHelper.GetCursorPositionParam(), DoubleClickTime);
    }

    private void OnTrayUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var icon = IconOf(sender);
        if (e.ChangedButton == MouseButton.Left)
            icon?.IconMouseDown(e.ChangedButton, MouseHelper.GetCursorPositionParam(), DoubleClickTime);
        icon?.IconMouseUp(e.ChangedButton, MouseHelper.GetCursorPositionParam(), DoubleClickTime);
        Overflow.IsOpen = false;
    }

    private void OnTrayEnter(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement element || IconOf(sender) is not { } icon)
            return;
        var scale = Scale;
        var location = element.PointToScreen(new Point(0, 0));
        icon.Placement = new ManagedShell.Interop.NativeMethods.Rect
        {
            Left = (int)location.X,
            Top = (int)location.Y,
            Right = (int)(element.ActualWidth * scale),
            Bottom = (int)(element.ActualHeight * scale),
        };
        icon.IconMouseEnter(MouseHelper.GetCursorPositionParam());
    }

    private void OnTrayLeave(object sender, MouseEventArgs e) => IconOf(sender)?.IconMouseLeave(MouseHelper.GetCursorPositionParam());

    private void OnTrayMove(object sender, MouseEventArgs e) => IconOf(sender)?.IconMouseMove(MouseHelper.GetCursorPositionParam());

    // Clock and status

    private unsafe void Tick()
    {
        var now = DateTime.Now;
        Time.Text = now.ToString("t", CultureInfo.CurrentCulture);
        Date.Text = now.ToString("d", CultureInfo.CurrentCulture);
        if (now.Second % 5 != 0 && BatteryGlyph.Text.Length > 0)
            return;

        SYSTEM_POWER_STATUS power;
        if (PInvoke.GetSystemPowerStatus(&power) && power.BatteryFlag != 128 && power.BatteryLifePercent <= 100)
        {
            var level = Math.Clamp(power.BatteryLifePercent / 10, 0, 10);
            var glyph = power.ACLineStatus == 1
                ? (level == 10 ? 0xE83E : 0xE85A + level)
                : (level == 10 ? 0xE83F : 0xE850 + level);
            BatteryGlyph.Text = ((char)glyph).ToString();
            BatteryGlyph.ToolTip = Loc.F(Strings.Common_Battery, power.BatteryLifePercent);
            BatteryGlyph.Visibility = Visibility.Visible;
        }
        else
            BatteryGlyph.Visibility = Visibility.Collapsed;

        var profile = global::Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
        NetworkGlyph.Text = profile is null ? "" : profile.IsWlanConnectionProfile ? "" : "";
    }

    private void OnStart(object sender, RoutedEventArgs e) => ShellHelper.ShowStartMenu();

    private void OnSearch(object sender, RoutedEventArgs e) => ShellHelper.ShowStartSearchMenu();

    private void OnTaskView(object sender, RoutedEventArgs e) => ShellHelper.ShowWindowSwitcher();

    private void OnBell(object sender, RoutedEventArgs e) => _openNotifications();

    public void SetNotificationCount(int count)
    {
        BellBadge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        BellCount.Text = count > 99 ? "99+" : count.ToString(CultureInfo.CurrentCulture);
    }

    private static void ToggleDesktop()
    {
        if (Type.GetTypeFromProgID("Shell.Application") is { } type && Activator.CreateInstance(type) is { } shell)
            type.InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, shell, null, CultureInfo.InvariantCulture);
    }
}

internal sealed class TaskButton(TaskbarEntry entry, ImageSource? icon, string title, ImageSource? overlay) : INotifyPropertyChanged
{
    private static readonly Brush Accent = Frozen(Color.FromRgb(0x5C, 0xC8, 0xFF));
    private static readonly Brush Running = Frozen(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));

    public TaskbarEntry Entry { get; private set; } = entry;
    public ImageSource? Icon { get; private set; } = icon;
    public string Title { get; private set; } = title;
    public ImageSource? Overlay { get; private set; } = overlay;
    public bool Dragging
    {
        get;
        set
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Opacity)));
        }
    }

    public double Opacity => Dragging ? 0.55 : 1;
    public double IndicatorWidth => Entry.IsActive ? 16 : Entry.IsRunning ? 6 : 0;
    public Brush IndicatorBrush => Entry.IsActive ? Accent : Running;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(TaskbarEntry entry, ImageSource? icon, string title, ImageSource? overlay)
    {
        Entry = entry;
        Icon = icon;
        Title = title;
        Overlay = overlay;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
