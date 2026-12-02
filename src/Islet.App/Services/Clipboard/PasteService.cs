using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Islet.App.Services;

// The island never takes focus, so Ctrl+V lands in whatever app the user was typing in.
internal static class PasteService
{
    public static void SendPaste()
    {
        Span<INPUT> inputs =
        [
            Key(VIRTUAL_KEY.VK_CONTROL, up: false),
            Key(VIRTUAL_KEY.VK_V, up: false),
            Key(VIRTUAL_KEY.VK_V, up: true),
            Key(VIRTUAL_KEY.VK_CONTROL, up: true),
        ];
        PInvoke.SendInput(inputs, System.Runtime.InteropServices.Marshal.SizeOf<INPUT>());
    }

    private static INPUT Key(VIRTUAL_KEY key, bool up)
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD };
        input.Anonymous.ki.wVk = key;
        input.Anonymous.ki.dwFlags = up ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0;
        return input;
    }
}
