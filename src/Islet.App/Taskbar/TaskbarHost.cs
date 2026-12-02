using Islet.App.Settings;
using ManagedShell;
using ManagedShell.Common.Enums;
using Microsoft.Win32;

namespace Islet.App.Taskbar;

// Lives on the WPF thread. Matches the Windows taskbar's auto-hide choice as it was before we hid it.
// The main display's bar always exists; with "Show on all displays" each other display gets its own bar.
internal sealed class TaskbarHost(Action openSettings, Action useWindowsTaskbar, Action openNotifications)
{
    private ShellManager? _shell;
    private TaskbarWindow? _window;
    private readonly List<TaskbarWindow> _secondary = [];
    private bool _autoHide;
    private bool _allDisplays;
    private bool _watchdog;
    private bool _fullScreen;
    private int _notificationCount;
    private System.Windows.Threading.DispatcherTimer? _keepHidden;
    private static Windows.System.DispatcherQueueController? s_compositionQueue;

    // Glass (the pill, the launcher) uses Windows.UI.Composition, which needs a dispatcher queue on the WPF thread.
    public static void EnsureCompositionQueue() =>
        s_compositionQueue ??= Interop.CompositionInterop.CreateDispatcherQueueForCurrentThread();

    public void Apply(bool enabled, bool allDisplays) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        _allDisplays = allDisplays;
        if (enabled)
            Enable();
        else
            Disable();
    });

    // A maximised window with an auto-hidden Windows taskbar covers the whole monitor too; only the island's rule
    // (covers the monitor and has no title bar, or Windows reports a game / presentation) counts as full screen.
    // That rule watches the island's display, so it only hides the main bar.
    public void SetFullScreen(bool fullScreen) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        _fullScreen = fullScreen;
        _window?.OnFullScreenChanged(fullScreen);
    });

    public void SetNotificationCount(int count) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        _notificationCount = count;
        _window?.SetNotificationCount(count);
    });

    public void Shutdown() => WpfHost.Dispatcher.Invoke(Disable, TimeSpan.FromSeconds(5));

    private void Enable()
    {
        if (_shell is not null)
        {
            _window?.SetPerMonitor(_allDisplays);
            SyncSecondaryBars();
            return;
        }
        TaskbarGuard.MarkHidden();
        if (!_watchdog)
        {
            TaskbarGuard.StartWatchdog();
            _watchdog = true;
        }

        EnsureCompositionQueue();
        var config = ShellManager.DefaultShellConfig;
        config.TaskIconSize = IconSize.Large;
        _shell = new ShellManager(config);
        // Demo mode (ISLET_DEMO) keeps the bar in view for screenshots.
        _autoHide = Environment.GetEnvironmentVariable("ISLET_DEMO") is not { Length: > 0 }
            && (_shell.ExplorerHelper.GetTaskbarState() & ManagedShell.Interop.NativeMethods.ABState.AutoHide) != 0;
        TaskbarGuard.HideExplorer();
        _keepHidden = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(1), System.Windows.Threading.DispatcherPriority.Background, (_, _) =>
        {
            if (TaskbarGuard.ExplorerShowing())
                TaskbarGuard.HideExplorer();
        }, WpfHost.Dispatcher);
        _window = new TaskbarWindow(_shell, _autoHide, null, _allDisplays, openSettings, useWindowsTaskbar, openNotifications);
        _window.SetNotificationCount(_notificationCount);
        _window.Show();
        _window.OnFullScreenChanged(_fullScreen);
        SyncSecondaryBars();
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
    }

    private void Disable()
    {
        if (_shell is null)
            return;
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _keepHidden?.Stop();
        _keepHidden = null;
        foreach (var bar in _secondary)
            bar.Close();
        _secondary.Clear();
        _window?.Close();
        _window = null;
        _shell.Dispose();
        _shell = null;
        TaskbarGuard.RestoreIfMarked();
    }

    private void OnDisplaysChanged(object? sender, EventArgs e) => WpfHost.Dispatcher.BeginInvoke(SyncSecondaryBars);

    // Displays are matched by device name: monitor handles are reissued when displays come and go.
    private void SyncSecondaryBars()
    {
        if (_shell is null)
            return;
        var wanted = _allDisplays
            ? System.Windows.Forms.Screen.AllScreens.Where(s => !s.Primary).Select(s => s.DeviceName).ToHashSet()
            : [];
        foreach (var bar in _secondary.Where(b => !wanted.Contains(b.ScreenDevice!)).ToList())
        {
            bar.Close();
            _secondary.Remove(bar);
        }
        foreach (var device in wanted.Where(d => _secondary.All(b => b.ScreenDevice != d)))
        {
            var bar = new TaskbarWindow(_shell, _autoHide, device, perMonitor: true, openSettings, useWindowsTaskbar, openNotifications);
            bar.Show();
            _secondary.Add(bar);
        }
    }
}
