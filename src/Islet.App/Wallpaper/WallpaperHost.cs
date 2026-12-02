using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Islet.App.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Wallpaper;

// A looping, muted video behind the desktop icons. Progman receiving message 0x052C makes Explorer split the
// wallpaper into its own "WorkerW" window. Windows 11 24H2 and later keep that WorkerW inside Progman: our window
// joins Progman as a child placed under the icon view (SHELLDLL_DefView) and above the WorkerW. Earlier versions
// make WorkerW a top-level window after the one hosting the icons; there our window becomes its child.
internal sealed class WallpaperHost
{
    private const uint SpawnWorkerW = 0x052C;
    private const uint SpiGetDeskWallpaper = 0x0073;
    private const uint SpiSetDeskWallpaper = 0x0014;

    private System.Windows.Window? _window;
    private MediaElement? _video;
    private string _path = "";
    private bool _paused;

    public void Apply(string path) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        path = File.Exists(path) ? path : "";
        if (path == _path)
            return;
        _path = path;
        Stop();
        if (path.Length > 0)
            Start(path);
    });

    // Paused (not closed) while a full-screen app or game is in front, so it costs nothing and resumes instantly.
    public void SetPaused(bool paused) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        if (paused == _paused)
            return;
        _paused = paused;
        if (paused)
            _video?.Pause();
        else
            _video?.Play();
    });

    public void Shutdown() => WpfHost.Dispatcher.Invoke(Stop, TimeSpan.FromSeconds(3));

    private void Start(string path)
    {
        var (host, icons, worker) = FindHost();
        if (host.IsNull)
            return;

        _video = new MediaElement
        {
            Source = new Uri(path),
            LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Manual,
            IsMuted = true,
            Stretch = Stretch.UniformToFill,
        };
        _video.MediaEnded += (_, _) =>
        {
            _video.Position = TimeSpan.Zero;
            if (!_paused)
                _video.Play();
        };
        _window = new System.Windows.Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Background = Brushes.Black,
            Content = _video,
            Left = -32000,
            Top = -32000,
            Width = 1,
            Height = 1,
        };
        var hwnd = new HWND(new WindowInteropHelper(_window).EnsureHandle());
        var style = (WINDOW_STYLE)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        PInvoke.SetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE, (nint)((style & ~WINDOW_STYLE.WS_POPUP) | WINDOW_STYLE.WS_CHILD));
        PInvoke.SetParent(hwnd, host);
        PInvoke.GetClientRect(host, out var area);
        _window.Show();
        PInvoke.SetWindowPos(hwnd, icons.IsNull ? HWND.Null : icons, 0, 0, area.right - area.left, area.bottom - area.top,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW | (icons.IsNull ? SET_WINDOW_POS_FLAGS.SWP_NOZORDER : 0));
        if (!worker.IsNull)
            PInvoke.SetWindowPos(worker, hwnd, 0, 0, 0, 0, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE);
        if (!_paused)
            _video.Play();
    }

    private unsafe void Stop()
    {
        if (_window is null)
            return;
        _video?.Stop();
        _video?.Close();
        _window.Close();
        _window = null;
        _video = null;

        // Re-apply the current picture so the desktop does not stay black where the video was.
        var buffer = stackalloc char[260];
        if (PInvoke.SystemParametersInfo((SYSTEM_PARAMETERS_INFO_ACTION)SpiGetDeskWallpaper, 260, buffer, 0))
            PInvoke.SystemParametersInfo((SYSTEM_PARAMETERS_INFO_ACTION)SpiSetDeskWallpaper, 0, buffer, SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_SENDCHANGE);
    }

    // Returns the parent for our window, the icon view to sit under (24H2+) and the wallpaper WorkerW to sit above.
    private static unsafe (HWND Host, HWND Icons, HWND Worker) FindHost()
    {
        var progman = PInvoke.FindWindow("Progman", null);
        if (progman.IsNull)
            return default;
        nuint result;
        PInvoke.SendMessageTimeout(progman, SpawnWorkerW, default, default, SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_NORMAL, 1000, &result);

        var worker = PInvoke.FindWindowEx(progman, HWND.Null, "WorkerW", null);
        if (!worker.IsNull)
            return (progman, PInvoke.FindWindowEx(progman, HWND.Null, "SHELLDLL_DefView", null), worker);

        var found = HWND.Null;
        PInvoke.EnumWindows((top, _) =>
        {
            if (PInvoke.FindWindowEx(top, HWND.Null, "SHELLDLL_DefView", null).IsNull)
                return true;
            found = PInvoke.FindWindowEx(HWND.Null, top, "WorkerW", null);
            return false;
        }, default);
        return (found, HWND.Null, HWND.Null);
    }
}
