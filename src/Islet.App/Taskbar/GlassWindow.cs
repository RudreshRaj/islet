using System.Numerics;
using System.Runtime.InteropServices;
using Islet.App.Interop;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Taskbar;

// A click-through window that only draws the blurred, rounded backdrop. It owns the WPF bar, so the bar always
// sits directly above it. (A composition target on the WPF window itself ends up covering WPF's content.)
internal sealed unsafe class GlassWindow : IDisposable
{
    private const string ClassName = "Islet.TaskbarGlass";
    private static readonly WNDPROC Procedure = (hwnd, msg, wParam, lParam) => msg == PInvoke.WM_NCHITTEST
        ? (LRESULT)(-1)
        : PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);

    private static Compositor? s_compositor;

    private readonly DesktopWindowTarget _target;
    private readonly SpriteVisual _glass;
    private readonly CompositionRoundedRectangleGeometry _clip;

    public GlassWindow()
    {
        Handle = Create();
        BOOL on = true;
        PInvoke.DwmSetWindowAttribute(Handle, DWMWINDOWATTRIBUTE.DWMWA_USE_HOSTBACKDROPBRUSH, &on, (uint)sizeof(BOOL));

        s_compositor ??= new Compositor();
        _target = CompositionInterop.CreateDesktopWindowTarget(s_compositor, Handle, topmost: true);
        _clip = s_compositor.CreateRoundedRectangleGeometry();
        _glass = s_compositor.CreateSpriteVisual();
        _glass.Brush = s_compositor.CreateHostBackdropBrush();
        _glass.Clip = s_compositor.CreateGeometricClip(_clip);
        _target.Root = _glass;
    }

    public HWND Handle { get; }

    public void Place(int x, int y, int width, int height, float radius, bool visible)
    {
        _glass.Size = new Vector2(width, height);
        _clip.Size = new Vector2(width, height);
        _clip.CornerRadius = new Vector2(radius);
        PInvoke.SetWindowPos(Handle, new HWND(-1), x, y, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | (visible ? SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW : SET_WINDOW_POS_FLAGS.SWP_HIDEWINDOW));
    }

    public void Dispose()
    {
        _target.Dispose();
        _glass.Dispose();
        PInvoke.DestroyWindow(Handle);
    }

    private static HWND Create()
    {
        var module = PInvoke.GetModuleHandle((char*)null);
        var instance = new HINSTANCE(module.Value);
        fixed (char* className = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Procedure,
                hInstance = instance,
                lpszClassName = className,
            };
            PInvoke.RegisterClassEx(in wc);
            var hwnd = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_TOPMOST |
                WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TRANSPARENT,
                className, null, WINDOW_STYLE.WS_POPUP, 0, 0, 1, 1, HWND.Null, HMENU.Null, instance, null);
            if (hwnd.IsNull)
                throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
            return hwnd;
        }
    }
}
