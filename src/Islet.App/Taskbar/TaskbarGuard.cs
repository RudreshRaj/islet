using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Taskbar;

// Hiding the Windows taskbar outlives our process, so a marker file records that it is hidden (and how it was
// set up before). Whoever finds the marker puts the taskbar back: a clean exit, the crash handler, the watchdog
// process when we are killed, or the next start after anything else.
internal static class TaskbarGuard
{
    public const string WatchdogArgument = "--taskbar-watchdog";

    private const uint AbmGetState = 0x4;
    private const uint AbmSetState = 0xA;
    private const uint AbsAutoHide = 0x1;

    private static readonly string Marker =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Islet", "taskbar-hidden");

    public static bool IsMarked => File.Exists(Marker);

    public static void MarkHidden()
    {
        if (IsMarked)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(Marker)!);
        File.WriteAllText(Marker, GetState().ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public static void ClearMark()
    {
        try
        {
            File.Delete(Marker);
        }
        catch (IOException)
        {
            // Next start retries.
        }
    }

    public static void RestoreIfMarked()
    {
        if (!IsMarked)
            return;
        var state = uint.TryParse(File.ReadAllText(Marker), out var saved) ? saved : 0u;
        SetState(state);
        foreach (var tray in TrayWindows())
        {
            PInvoke.SetWindowRgn(tray, HRGN.Null, true);
            PInvoke.ShowWindow(tray, SHOW_WINDOW_CMD.SW_SHOWNA);
        }
        // Apps re-add their tray icons to Explorer when it announces a (re)created taskbar.
        PInvoke.PostMessage(HWND.HWND_BROADCAST, PInvoke.RegisterWindowMessage("TaskbarCreated"), default, default);
        ClearMark();
    }

    // The Windows taskbar stays a visible window (touchpad gestures such as the four-finger swipe for Task View are
    // tied to it) but gets an empty shape, so it draws nothing and takes no clicks. Auto-hide keeps it from
    // reserving screen space.
    public static void HideExplorer()
    {
        SetState(AbsAutoHide);
        foreach (var tray in TrayWindows())
        {
            PInvoke.SetWindowRgn(tray, PInvoke.CreateRectRgn(0, 0, 0, 0), true);
            if (!PInvoke.IsWindowVisible(tray))
                PInvoke.ShowWindow(tray, SHOW_WINDOW_CMD.SW_SHOWNA);
        }
    }

    // Explorer drops the shape when it restarts or rebuilds the taskbar; then it needs hiding again.
    public static bool ExplorerShowing()
    {
        foreach (var tray in TrayWindows())
        {
            var probe = PInvoke.CreateRectRgn(0, 0, 0, 0);
            var kind = PInvoke.GetWindowRgn(tray, probe);
            PInvoke.DeleteObject(probe);
            // No shape, or a shape someone else set (another taskbar tool restoring on exit): ours is gone.
            if (kind != GDI_REGION_TYPE.NULLREGION)
                return true;
        }
        return false;
    }

    public static void StartWatchdog()
    {
        var exe = Environment.ProcessPath;
        if (exe is null)
            return;
        Process.Start(new ProcessStartInfo(exe, $"{WatchdogArgument} {Environment.ProcessId}") { UseShellExecute = false });
    }

    public static void RunWatchdog(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var pid))
            return;
        try
        {
            using var parent = Process.GetProcessById(pid);
            while (IsMarked && !parent.WaitForExit(2000))
            {
            }
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
        Thread.Sleep(500);
        RestoreIfMarked();
    }

    private static uint GetState()
    {
        var data = new APPBARDATA { cbSize = (uint)Marshal.SizeOf<APPBARDATA>(), hWnd = ExplorerTray() };
        return (uint)PInvoke.SHAppBarMessage(AbmGetState, ref data);
    }

    private static void SetState(uint state)
    {
        var data = new APPBARDATA
        {
            cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
            hWnd = ExplorerTray(),
            lParam = (LPARAM)(nint)state,
        };
        PInvoke.SHAppBarMessage(AbmSetState, ref data);
    }

    // The replacement taskbar registers its own Shell_TrayWnd to receive tray icons; skip ours.
    private static unsafe HWND ExplorerTray()
    {
        var hwnd = PInvoke.FindWindowEx(HWND.Null, HWND.Null, "Shell_TrayWnd", null);
        while (!hwnd.IsNull)
        {
            uint pid;
            PInvoke.GetWindowThreadProcessId(hwnd, &pid);
            if (pid != (uint)Environment.ProcessId)
                return hwnd;
            hwnd = PInvoke.FindWindowEx(HWND.Null, hwnd, "Shell_TrayWnd", null);
        }
        return HWND.Null;
    }

    private static IEnumerable<HWND> TrayWindows()
    {
        var primary = ExplorerTray();
        if (!primary.IsNull)
            yield return primary;
        var secondary = PInvoke.FindWindowEx(HWND.Null, HWND.Null, "Shell_SecondaryTrayWnd", null);
        while (!secondary.IsNull)
        {
            yield return secondary;
            secondary = PInvoke.FindWindowEx(HWND.Null, secondary, "Shell_SecondaryTrayWnd", null);
        }
    }
}
