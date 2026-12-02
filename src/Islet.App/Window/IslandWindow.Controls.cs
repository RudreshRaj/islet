using Islet.App.Services;
using Islet.Core.Audio;
using Islet.Core.Clipboard;
using Islet.Core.Controls;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    private QuickControlsService? _controls;

    private ControlsState ControlsView => (_controls?.State ?? new ControlsState()) with
    {
        SpeakerMuted = _audio.SpeakerMuted,
        MicrophoneMuted = _audio.MicrophoneMuted,
        BatteryPercent = _power is { HasBattery: true } p ? p.Percent : null,
        Charging = _power is { PluggedIn: true },
        Recording = RecordingElapsed,
        Network = Demo ? DemoNetwork : _controls?.State.Network,
    };

    private void OnTile(QuickTile tile)
    {
        if (_controls is null || !ControlsView.IsAvailable(tile))
            return;
        switch (tile)
        {
            case QuickTile.Wifi or QuickTile.Bluetooth:
                _ = _controls.ToggleRadioAsync(tile);
                break;
            case QuickTile.Speaker:
                _audio.ToggleSpeakerMute();
                break;
            case QuickTile.Microphone:
                _audio.ToggleMicrophoneMute();
                break;
            case QuickTile.PowerMode:
                _controls.CyclePowerMode();
                break;
            case QuickTile.NightLight:
                QuickControlsService.OpenNightLightSettings();
                break;
            case QuickTile.Lock:
                QuickControlsService.Lock();
                break;
            case QuickTile.Screenshot:
                _ = TakeScreenshotAsync();
                break;
            case QuickTile.Snip:
                ClosePinned();
                Change(() => _island.SetHovered(false, Now));
                CaptureService.Snip();
                break;
            case QuickTile.CopyText:
                ClosePinned();
                Change(() => _island.SetHovered(false, Now));
                _ocrUntil = Now + TimeSpan.FromMinutes(1);
                CaptureService.Snip();
                break;
            case QuickTile.Record:
                ToggleRecording();
                break;
            case QuickTile.Sleep:
                Change(() => _island.SetHovered(false, Now));
                _ = Task.Delay(300).ContinueWith(_ => QuickControlsService.Sleep(), TaskScheduler.Default);
                break;
        }
        _dirty = true;
    }

    private TimeSpan? _ocrUntil;

    // The island hides itself for the shot, then the normal visibility rules bring it back.
    private async Task TakeScreenshotAsync()
    {
        ClosePinned();
        Change(() => _island.SetOccluded(true, Now));
        await Task.Delay(250);
        var info = new MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        PInvoke.GetMonitorInfo(_monitor, ref info);
        var m = info.rcMonitor;
        var shot = await Task.Run(() => CaptureService.Screenshot(new System.Drawing.Rectangle(m.left, m.top, m.right - m.left, m.bottom - m.top)));
        Post(() =>
        {
            _occlusion.Evaluate();
            _clipboard?.Write(ClipItem.FromImage(shot.Png, shot.Width, shot.Height, DateTimeOffset.Now));
            ShowHud(HudState.Copied(Strings.Capture_ScreenshotSaved));
        });
    }

    private async Task CopyTextFromAsync(byte[] png)
    {
        var text = await CaptureService.RecognizeAsync(png);
        Post(() =>
        {
            if (text is null)
            {
                ShowHud(HudState.Copied(Strings.Capture_NoText));
                return;
            }
            _clipboard?.Write(ClipItem.FromText(text, DateTimeOffset.Now));
            ShowHud(HudState.Copied(text.ReplaceLineEndings(" ")));
        });
    }
}
