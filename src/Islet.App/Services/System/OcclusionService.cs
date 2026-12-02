using System.Diagnostics;
using Islet.Core.Geometry;
using Islet.Core.Rules;
using Islet.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Services;

// FullScreen is the raw "a real full-screen app is in front" signal, independent of the island's settings; the taskbar uses it.
internal readonly record struct IslandVisibility(bool Hidden, bool Slim, bool FullScreen);

// Decides, from the foreground window, whether the island hides, goes slim, or moves to another monitor.
internal sealed class OcclusionService : IDisposable
{
    private static readonly string[] ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    private readonly HWND _island;
    private readonly Action<IslandVisibility> _onVisibility;
    private readonly Action<HMONITOR> _onMonitor;
    private readonly WINEVENTPROC _callback;
    private readonly HWINEVENTHOOK _foregroundHook;
    private readonly HWINEVENTHOOK _locationHook;
    private readonly Dictionary<uint, string> _processNames = [];
    private AppSettings _settings = new();
    private IslandVisibility? _last;

    public OcclusionService(HWND island, Action<IslandVisibility> onVisibility, Action<HMONITOR> onMonitor)
    {
        _island = island;
        _onVisibility = onVisibility;
        _onMonitor = onMonitor;
        _callback = OnWinEvent;
        const uint flags = PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS;
        _foregroundHook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND, HMODULE.Null, _callback, 0, 0, flags);
        _locationHook = PInvoke.SetWinEventHook(PInvoke.EVENT_OBJECT_LOCATIONCHANGE, PInvoke.EVENT_OBJECT_LOCATIONCHANGE, HMODULE.Null, _callback, 0, 0, flags);
    }

    public void Apply(AppSettings settings)
    {
        _settings = settings;
        _last = null;
        Evaluate();
    }

    public void Evaluate()
    {
        var foreground = PInvoke.GetForegroundWindow();
        var usable = !foreground.IsNull && foreground != _island;

        if (usable && _settings.Monitor == MonitorMode.FollowActiveWindow && !IsShell(foreground))
        {
            var target = PInvoke.MonitorFromWindow(foreground, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
            if (target != PInvoke.MonitorFromWindow(_island, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST))
                _onMonitor(target);
        }

        var behaviour = usable ? _settings.BehaviourFor(ProcessName(foreground)) : RuleBehaviour.Normal;
        var fullScreenApp = OcclusionRules.ShouldHide(ForegroundRect(foreground, usable, out var isShell, out var hasCaption), IslandMonitor(), isShell, hasCaption, NotificationState());
        var fullscreen = _settings.HideInFullscreen && fullScreenApp;
        var visibility = new IslandVisibility(fullscreen || behaviour == RuleBehaviour.Hide, behaviour == RuleBehaviour.Slim, fullScreenApp);

        if (visibility == _last)
            return;
        _last = visibility;
        _onVisibility(visibility);
    }

    public void Dispose()
    {
        PInvoke.UnhookWinEvent(_foregroundHook);
        PInvoke.UnhookWinEvent(_locationHook);
    }

    private void OnWinEvent(HWINEVENTHOOK hook, uint @event, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (@event == PInvoke.EVENT_OBJECT_LOCATIONCHANGE && (idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || hwnd != PInvoke.GetForegroundWindow()))
            return;
        Evaluate();
    }

    private RectI? ForegroundRect(HWND foreground, bool usable, out bool isShell, out bool hasCaption)
    {
        isShell = false;
        hasCaption = false;
        if (!usable)
            return null;

        if (PInvoke.MonitorFromWindow(foreground, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONULL) !=
            PInvoke.MonitorFromWindow(_island, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY))
            return null;

        isShell = IsShell(foreground);
        var style = (WINDOW_STYLE)PInvoke.GetWindowLong(foreground, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        hasCaption = (style & WINDOW_STYLE.WS_CAPTION) == WINDOW_STYLE.WS_CAPTION;
        if (!PInvoke.GetWindowRect(foreground, out var rect))
            return null;
        return new RectI(rect.left, rect.top, rect.right, rect.bottom);
    }

    private unsafe string? ProcessName(HWND hwnd)
    {
        uint pid;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        if (pid == 0)
            return null;
        if (_processNames.TryGetValue(pid, out var cached))
            return cached;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (_processNames.Count > 256)
                _processNames.Clear();
            return _processNames[pid] = process.ProcessName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool IsShell(HWND hwnd) => hwnd == PInvoke.GetShellWindow() || ShellClasses.Contains(ClassName(hwnd));

    private RectI IslandMonitor()
    {
        var info = new MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        PInvoke.GetMonitorInfo(PInvoke.MonitorFromWindow(_island, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY), ref info);
        var r = info.rcMonitor;
        return new RectI(r.left, r.top, r.right, r.bottom);
    }

    private static UserNotificationState NotificationState() =>
        PInvoke.SHQueryUserNotificationState(out var state).Succeeded
            ? (UserNotificationState)(int)state
            : UserNotificationState.AcceptsNotifications;

    private static unsafe string ClassName(HWND hwnd)
    {
        Span<char> buffer = stackalloc char[256];
        fixed (char* p = buffer)
        {
            var length = PInvoke.GetClassName(hwnd, p, buffer.Length);
            return new string(p, 0, length);
        }
    }
}
