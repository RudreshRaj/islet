using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Taskbar;

// The bar floats as a centred pill above the bottom edge. Its glass is the same host-backdrop blur as the island,
// drawn by GlassWindow right underneath with an anti-aliased rounded clip, so the curve stays smooth.
internal sealed partial class TaskbarWindow
{
    private const double BottomGap = 8;
    private const double CornerRadius = 20;
    private const uint AbmNew = 0, AbmRemove = 1, AbmQueryPos = 2, AbmSetPos = 3;
    private const uint AbeBottom = 3;
    private const uint AbnPosChanged = 1;

    private readonly GlassWindow _glass = new();
    private HWND _hwnd;
    private uint _appBarMessage;
    private bool _appBar;
    private bool _fullScreen;
    private bool _shown = true;
    private double _offset;
    private TimeSpan _pointerAwaySince;
    private readonly DispatcherTimer _autoHide;
    private DispatcherTimer? _slide;

    private bool AutoHides { get; }

    private double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private unsafe void InitPlacement()
    {
        _hwnd = new HWND(new WindowInteropHelper(this).Handle);
        var style = PInvoke.GetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        PInvoke.SetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE,
            style | (nint)(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE));

        var corners = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND;
        PInvoke.DwmSetWindowAttribute(_hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, sizeof(DWM_WINDOW_CORNER_PREFERENCE));

        HwndSource.FromHwnd(_hwnd).AddHook(WndProc);
        if (!AutoHides)
            RegisterAppBar();

        SizeChanged += (_, _) => Place();
        Place();
    }

    private void DisposePlacement()
    {
        _autoHide.Stop();
        _slide?.Stop();
        if (_appBar)
        {
            var data = AppBarData();
            PInvoke.SHAppBarMessage(AbmRemove, ref data);
            _appBar = false;
        }
        _glass.Dispose();
    }

    private System.Drawing.Rectangle MonitorBounds => ThisScreen.Bounds;

    private void Place()
    {
        if (_hwnd.IsNull)
            return;
        var scale = Scale;
        var bounds = MonitorBounds;
        var width = (int)Math.Ceiling(ActualWidth * scale);
        var height = (int)Math.Ceiling(ActualHeight * scale);
        var x = bounds.Left + (bounds.Width - width) / 2;
        var shownY = bounds.Bottom - height - (int)(BottomGap * scale);
        var hiddenY = bounds.Bottom + 2;
        var y = (int)Math.Round(shownY + (hiddenY - shownY) * _offset);
        _glass.Place(x, y, width, height, (float)(CornerRadius * scale), !_fullScreen);
        PInvoke.SetWindowPos(_hwnd, new HWND(-1), x, y, width, height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    // Auto-hide: slide below the screen edge; bring it back when the pointer touches the bottom edge near the middle.
    private void OnAutoHideTick()
    {
        if (_fullScreen)
            return;
        PInvoke.GetCursorPos(out var cursor);
        var bounds = MonitorBounds;
        var scale = Scale;
        var halfWidth = ActualWidth * scale / 2 + 60 * scale;
        var nearMiddle = Math.Abs(cursor.X - (bounds.Left + bounds.Width / 2.0)) <= halfWidth;
        var now = TimeSpan.FromMilliseconds(Environment.TickCount64);

        if (!_shown)
        {
            if (nearMiddle && cursor.Y >= bounds.Bottom - 2)
                SlideTo(true);
            return;
        }

        var over = cursor.Y >= bounds.Bottom - (ActualHeight + BottomGap + 16) * scale && nearMiddle;
        if (over || AnyFlyoutOpen || ContextMenuOpen)
        {
            _pointerAwaySince = now;
            return;
        }
        if (now - _pointerAwaySince > TimeSpan.FromMilliseconds(600))
            SlideTo(false);
    }

    private static bool ContextMenuOpen => System.Windows.Input.Mouse.Captured is not null;

    private void SlideTo(bool show)
    {
        if (_shown == show)
            return;
        _shown = show;
        _pointerAwaySince = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var from = _offset;
        var to = show ? 0d : 1d;
        var start = Environment.TickCount64;
        var duration = show ? 220d : 180d;
        _slide?.Stop();
        _slide = new DispatcherTimer(TimeSpan.FromMilliseconds(8), DispatcherPriority.Render, (_, _) =>
        {
            var t = Math.Clamp((Environment.TickCount64 - start) / duration, 0, 1);
            var eased = 1 - Math.Pow(1 - t, 3);
            _offset = from + (to - from) * eased;
            Place();
            if (t >= 1)
                _slide!.Stop();
        }, Dispatcher);
        _slide.Start();
    }

    public void OnFullScreenChanged(bool fullScreen)
    {
        if (_fullScreen == fullScreen)
            return;
        _fullScreen = fullScreen;
        if (fullScreen)
            Hide();
        else
            Show();
        Place();
    }

    // Without auto-hide the bar reserves its strip so maximised windows stop above it.
    private void RegisterAppBar()
    {
        _appBarMessage = PInvoke.RegisterWindowMessage("Islet.AppBar");
        var data = AppBarData();
        data.uCallbackMessage = _appBarMessage;
        PInvoke.SHAppBarMessage(AbmNew, ref data);
        _appBar = true;
        ReserveSpace();
    }

    private void ReserveSpace()
    {
        var bounds = MonitorBounds;
        var reserved = (int)Math.Ceiling((Height + BottomGap * 2) * Scale);
        var data = AppBarData();
        data.uEdge = AbeBottom;
        data.rc = new RECT(bounds.Left, bounds.Bottom - reserved, bounds.Right, bounds.Bottom);
        PInvoke.SHAppBarMessage(AbmQueryPos, ref data);
        data.rc.top = data.rc.bottom - reserved;
        PInvoke.SHAppBarMessage(AbmSetPos, ref data);
    }

    private APPBARDATA AppBarData() => new() { cbSize = (uint)Marshal.SizeOf<APPBARDATA>(), hWnd = _hwnd };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_appBar && msg == _appBarMessage)
        {
            switch ((uint)wParam)
            {
                case AbnPosChanged:
                    ReserveSpace();
                    break;
            }
            handled = true;
        }
        else if (msg is (int)PInvoke.WM_DPICHANGED or (int)PInvoke.WM_DISPLAYCHANGE)
        {
            Dispatcher.BeginInvoke(Place);
            if (_appBar)
                Dispatcher.BeginInvoke(ReserveSpace);
        }
        else if (msg == (int)PInvoke.WM_MOUSEACTIVATE)
        {
            handled = true;
            return (IntPtr)PInvoke.MA_NOACTIVATE;
        }
        return IntPtr.Zero;
    }
}
