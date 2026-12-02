using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Services;

internal enum HookedKey
{
    VolumeUp,
    VolumeDown,
    VolumeMute,
    CapsLock,
    NumLock,
    Up,
    Down,
    Enter,
    Escape,
    Backspace,
}

// Low-level hook callbacks run on the installing (UI) thread through its message loop, so they must stay fast.
internal sealed class KeyboardHookService : IDisposable
{
    private readonly HOOKPROC _callback;
    private readonly UnhookWindowsHookExSafeHandle _hook;
    private readonly Func<HookedKey, bool> _onKeyDown;
    private readonly Action<HookedKey> _onKeyUp;
    private readonly Func<bool> _wantsText;
    private readonly Action<char> _onChar;
    private readonly HashSet<HookedKey> _swallowed = [];
    private readonly HashSet<uint> _swallowedText = [];

    // onKeyDown returns true when the key was handled and must not reach Windows (e.g. no system volume flyout).
    // While wantsText is true, printable keys are turned into characters for onChar and kept from the focused app.
    public KeyboardHookService(Func<HookedKey, bool> onKeyDown, Action<HookedKey> onKeyUp, Func<bool> wantsText, Action<char> onChar)
    {
        _onKeyDown = onKeyDown;
        _onKeyUp = onKeyUp;
        _wantsText = wantsText;
        _onChar = onChar;
        _callback = OnKey;
        _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _callback, PInvoke.GetModuleHandle((string?)null), 0);
    }

    public static bool IsToggled(HookedKey key) =>
        (PInvoke.GetKeyState((int)(key == HookedKey.CapsLock ? VIRTUAL_KEY.VK_CAPITAL : VIRTUAL_KEY.VK_NUMLOCK)) & 1) != 0;

    public void Dispose() => _hook.Dispose();

    private unsafe LRESULT OnKey(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code >= 0 && OnText((uint)wParam.Value, (KBDLLHOOKSTRUCT*)lParam.Value))
            return (LRESULT)1;
        if (code >= 0 && Map((VIRTUAL_KEY)((KBDLLHOOKSTRUCT*)lParam.Value)->vkCode) is { } key)
        {
            var message = (uint)wParam.Value;
            if (message is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN)
            {
                if (_onKeyDown(key))
                {
                    _swallowed.Add(key);
                    return (LRESULT)1;
                }
            }
            else
            {
                _onKeyUp(key);
                if (_swallowed.Remove(key))
                    return (LRESULT)1;
            }
        }
        return PInvoke.CallNextHookEx(null, code, wParam, lParam);
    }

    private unsafe bool OnText(uint message, KBDLLHOOKSTRUCT* info)
    {
        var down = message is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
        if (!down)
            return _swallowedText.Remove(info->vkCode);
        if (!_wantsText() || Map((VIRTUAL_KEY)info->vkCode) is not null || Held(VIRTUAL_KEY.VK_CONTROL) || Held(VIRTUAL_KEY.VK_MENU)
            || Held(VIRTUAL_KEY.VK_LWIN) || Held(VIRTUAL_KEY.VK_RWIN) || Translate(info) is not { } ch)
            return false;
        _swallowedText.Add(info->vkCode);
        _onChar(ch);
        return true;
    }

    private static bool Held(VIRTUAL_KEY key) => PInvoke.GetAsyncKeyState((int)key) < 0;

    // The hook runs before the focused app sees the key, so the keyboard state is built by hand. Flag 4 keeps
    // ToUnicodeEx from disturbing dead-key state in the app that has focus.
    private static unsafe char? Translate(KBDLLHOOKSTRUCT* info)
    {
        var state = stackalloc byte[256];
        if (Held(VIRTUAL_KEY.VK_SHIFT))
            state[(int)VIRTUAL_KEY.VK_SHIFT] = 0x80;
        if ((PInvoke.GetKeyState((int)VIRTUAL_KEY.VK_CAPITAL) & 1) != 0)
            state[(int)VIRTUAL_KEY.VK_CAPITAL] = 1;
        var thread = PInvoke.GetWindowThreadProcessId(PInvoke.GetForegroundWindow());
        var buffer = stackalloc char[4];
        var count = PInvoke.ToUnicodeEx(info->vkCode, info->scanCode, state, buffer, 4, 4, PInvoke.GetKeyboardLayout(thread));
        return count == 1 && !char.IsControl(buffer[0]) ? buffer[0] : null;
    }

    private static HookedKey? Map(VIRTUAL_KEY vk) => vk switch
    {
        VIRTUAL_KEY.VK_VOLUME_UP => HookedKey.VolumeUp,
        VIRTUAL_KEY.VK_VOLUME_DOWN => HookedKey.VolumeDown,
        VIRTUAL_KEY.VK_VOLUME_MUTE => HookedKey.VolumeMute,
        VIRTUAL_KEY.VK_CAPITAL => HookedKey.CapsLock,
        VIRTUAL_KEY.VK_NUMLOCK => HookedKey.NumLock,
        VIRTUAL_KEY.VK_UP => HookedKey.Up,
        VIRTUAL_KEY.VK_DOWN => HookedKey.Down,
        VIRTUAL_KEY.VK_RETURN => HookedKey.Enter,
        VIRTUAL_KEY.VK_ESCAPE => HookedKey.Escape,
        VIRTUAL_KEY.VK_BACK => HookedKey.Backspace,
        _ => null,
    };
}
