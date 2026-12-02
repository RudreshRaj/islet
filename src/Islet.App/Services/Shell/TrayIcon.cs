using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Services;

internal enum TrayCommand
{
    None,
    OpenSettings,
    ToggleStartup,
    ToggleTaskbar,
    ApplyUpdate,
    Quit,
}

internal sealed class TrayIcon : IDisposable
{
    public const uint CallbackMessage = PInvoke.WM_APP + 1;

    // Roslyn embeds <ApplicationIcon> as icon group 32512.
    private const int AppIconId = 32512;

    private readonly HWND _hwnd;

    public TrayIcon(HWND hwnd)
    {
        _hwnd = hwnd;
        Add();
    }

    public unsafe void Add()
    {
        var data = CreateData();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP;
        data.uCallbackMessage = CallbackMessage;
        var module = PInvoke.GetModuleHandle((char*)null);
        var size = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        data.hIcon = (HICON)(nint)PInvoke.LoadImage(new HINSTANCE(module.Value), (char*)AppIconId, GDI_IMAGE_TYPE.IMAGE_ICON, size, size, IMAGE_FLAGS.LR_DEFAULTCOLOR).Value;
        data.szTip = "Islet";
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, in data);
    }

    public unsafe TrayCommand HandleMessage(LPARAM lParam, bool glassTaskbar, string? updateVersion)
    {
        var mouse = (uint)(lParam.Value & 0xFFFF);
        if (mouse == PInvoke.WM_LBUTTONUP)
            return TrayCommand.OpenSettings;
        if (mouse != PInvoke.WM_RBUTTONUP && mouse != PInvoke.WM_CONTEXTMENU)
            return TrayCommand.None;

        var menu = PInvoke.CreatePopupMenu();
        try
        {
            var startupFlags = MENU_ITEM_FLAGS.MF_STRING | (StartupRegistration.IsEnabled ? MENU_ITEM_FLAGS.MF_CHECKED : 0);
            var taskbarFlags = MENU_ITEM_FLAGS.MF_STRING | (glassTaskbar ? MENU_ITEM_FLAGS.MF_CHECKED : 0);
            fixed (char* settings = Strings.Tray_Settings)
            fixed (char* startup = Strings.Tray_StartWithWindows)
            fixed (char* taskbar = Strings.Tray_GlassTaskbar)
            fixed (char* quit = Strings.Tray_Quit)
            fixed (char* update = Loc.F(Strings.Tray_RestartToUpdate, updateVersion))
            {
                if (updateVersion is not null)
                {
                    PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)TrayCommand.ApplyUpdate, update);
                    PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, (char*)null);
                }
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)TrayCommand.OpenSettings, settings);
                PInvoke.AppendMenu(menu, taskbarFlags, (nuint)TrayCommand.ToggleTaskbar, taskbar);
                PInvoke.AppendMenu(menu, startupFlags, (nuint)TrayCommand.ToggleStartup, startup);
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, (char*)null);
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)TrayCommand.Quit, quit);
            }
            PInvoke.GetCursorPos(out var cursor);
            PInvoke.SetForegroundWindow(_hwnd);
            var command = PInvoke.TrackPopupMenu(menu,
                TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON,
                cursor.X, cursor.Y, 0, _hwnd, (RECT*)null);
            return (TrayCommand)command.Value;
        }
        finally
        {
            PInvoke.DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        var data = CreateData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in data);
    }

    private NOTIFYICONDATAW CreateData() => new()
    {
        cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = 1,
    };
}
