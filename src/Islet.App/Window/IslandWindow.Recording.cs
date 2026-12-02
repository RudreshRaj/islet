using Islet.App.Services;
using Islet.Core.Audio;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    private ScreenRecorder? _recorder;
    private long _recordingStartedAt;

    private TimeSpan? RecordingElapsed =>
        _recorder is null ? null : TimeSpan.FromMilliseconds(Environment.TickCount64 - _recordingStartedAt);

    private void ToggleRecording()
    {
        if (_recorder is { } recorder)
        {
            _recorder = null;
            _ = FinishRecordingAsync(recorder);
            return;
        }
        try
        {
            ClosePinned();
            _recorder = ScreenRecorder.Start(_monitor, _settings.RecordSystemSound, _settings.RecordMicrophone);
            _recordingStartedAt = Environment.TickCount64;
            // Keeps the island (with its recording indicator) out of the video.
            PInvoke.SetWindowDisplayAffinity(_hwnd, WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE);
            Change(() => _island.SetRecording(true, Now));
        }
        catch (Exception e)
        {
            CrashLog.Write("recording", e.ToString());
            ShowHud(HudState.Copied(Strings.Recording_CouldNotStart));
        }
    }

    private async Task FinishRecordingAsync(ScreenRecorder recorder)
    {
        PInvoke.SetWindowDisplayAffinity(_hwnd, WINDOW_DISPLAY_AFFINITY.WDA_NONE);
        Change(() => _island.SetRecording(false, Now));
        var path = await recorder.StopAsync();
        Post(() => ShowHud(HudState.Copied(path is null ? Strings.Recording_CouldNotSave : Strings.Recording_Saved)));
    }

    private void StopRecordingForExit() => _recorder?.StopAsync().Wait(TimeSpan.FromSeconds(5));
}
