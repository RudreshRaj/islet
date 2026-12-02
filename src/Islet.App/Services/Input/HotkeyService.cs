using Islet.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Islet.App.Services;

internal sealed class HotkeyService(HWND hwnd) : IDisposable
{
    public const int MicrophoneMuteId = 1;
    public const int ClipboardId = 2;
    public const int BrightnessUpId = 3;
    public const int BrightnessDownId = 4;
    public const int LauncherId = 5;

    private readonly HashSet<int> _registered = [];

    // Returns false when the text is empty or invalid, or another app already owns the combination.
    public bool Register(int id, string text)
    {
        Unregister(id);
        if (!Hotkey.TryParse(text, out var hotkey))
            return false;
        if (!PInvoke.RegisterHotKey(hwnd, id, Modifiers(hotkey.Modifiers) | HOT_KEY_MODIFIERS.MOD_NOREPEAT, VirtualKey(hotkey.Key)))
            return false;
        _registered.Add(id);
        return true;
    }

    public void Dispose()
    {
        foreach (var id in _registered.ToList())
            Unregister(id);
    }

    private void Unregister(int id)
    {
        if (_registered.Remove(id))
            PInvoke.UnregisterHotKey(hwnd, id);
    }

    private static HOT_KEY_MODIFIERS Modifiers(HotkeyModifiers m) =>
        (m.HasFlag(HotkeyModifiers.Ctrl) ? HOT_KEY_MODIFIERS.MOD_CONTROL : 0) |
        (m.HasFlag(HotkeyModifiers.Alt) ? HOT_KEY_MODIFIERS.MOD_ALT : 0) |
        (m.HasFlag(HotkeyModifiers.Shift) ? HOT_KEY_MODIFIERS.MOD_SHIFT : 0) |
        (m.HasFlag(HotkeyModifiers.Win) ? HOT_KEY_MODIFIERS.MOD_WIN : 0);

    // Letters and digits share their ASCII codes with virtual-key codes; F1-F24 are contiguous from VK_F1.
    private static uint VirtualKey(string key) => key switch
    {
        "PageUp" => (uint)VIRTUAL_KEY.VK_PRIOR,
        "PageDown" => (uint)VIRTUAL_KEY.VK_NEXT,
        "Space" => (uint)VIRTUAL_KEY.VK_SPACE,
        { Length: 1 } => key[0],
        _ => (uint)VIRTUAL_KEY.VK_F1 + uint.Parse(key[1..]) - 1,
    };
}
