using Islet.App.Services;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    private CallService? _callService;

    private CallService CallPanel => _callService ??= new CallService(() => Post(() => _dirty = true));

    private void OnCallButton(int index)
    {
        if (index == 0)
            _audio.ToggleMicrophoneMute();
        else
            CallPanel.ToggleCamera();
        _dirty = true;
    }
}
