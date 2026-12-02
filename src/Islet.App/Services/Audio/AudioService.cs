using System.Runtime.InteropServices;
using Islet.Core.Audio;
using NAudio.CoreAudioApi;

namespace Islet.App.Services;

// Core Audio callbacks arrive on worker threads; everything that touches devices is marshalled through post.
internal sealed class AudioService(Action<Action> post, Action<HudState> onHud) : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private MMDeviceNotificationClient? _notifications;
    private MMDevice? _speakers;
    private MMDevice? _microphone;
    private bool? _microphoneMuted;

    public bool HasSpeakers => _speakers is not null;
    public bool SpeakerMuted => _speakers?.AudioEndpointVolume.Mute ?? false;
    public bool MicrophoneMuted => _microphoneMuted ?? false;

    public void Start()
    {
        _notifications = _enumerator.CreateNotificationClient(false);
        _notifications.DefaultDeviceChanged += OnDefaultDeviceChanged;
        AttachSpeakers();
        AttachMicrophone();
    }

    public void StepVolume(bool up)
    {
        if (_speakers is null)
            return;
        var volume = _speakers.AudioEndpointVolume;
        if (volume.Mute && up)
            volume.Mute = false;
        if (up)
            volume.VolumeStepUp();
        else
            volume.VolumeStepDown();
    }

    public void ToggleSpeakerMute()
    {
        if (_speakers is null)
            return;
        var volume = _speakers.AudioEndpointVolume;
        volume.Mute = !volume.Mute;
    }

    public void ToggleMicrophoneMute()
    {
        if (_microphone is null)
            return;
        var volume = _microphone.AudioEndpointVolume;
        volume.Mute = !volume.Mute;
    }

    public void Dispose()
    {
        _notifications?.Dispose();
        Release(ref _speakers, OnSpeakersChanged);
        Release(ref _microphone, OnMicrophoneChanged);
        _enumerator.Dispose();
    }

    private void AttachSpeakers()
    {
        Release(ref _speakers, OnSpeakersChanged);
        _speakers = TryGetDefault(DataFlow.Render, Role.Multimedia);
        if (_speakers is not null)
            _speakers.AudioEndpointVolume.OnVolumeNotification += OnSpeakersChanged;
    }

    private void AttachMicrophone()
    {
        Release(ref _microphone, OnMicrophoneChanged);
        _microphone = TryGetDefault(DataFlow.Capture, Role.Communications);
        _microphoneMuted = _microphone?.AudioEndpointVolume.Mute;
        if (_microphone is not null)
            _microphone.AudioEndpointVolume.OnVolumeNotification += OnMicrophoneChanged;
    }

    private MMDevice? TryGetDefault(DataFlow flow, Role role)
    {
        try
        {
            return _enumerator.GetDefaultAudioEndpoint(flow, role);
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static void Release(ref MMDevice? device, AudioEndpointVolumeNotificationDelegate handler)
    {
        if (device is null)
            return;
        device.AudioEndpointVolume.OnVolumeNotification -= handler;
        device.Dispose();
        device = null;
    }

    private void OnSpeakersChanged(AudioVolumeNotificationData data) =>
        onHud(HudState.Volume(data.MasterVolume, data.Muted));

    // Apps with automatic gain control change the mic level constantly; only a mute flip is worth a HUD.
    private void OnMicrophoneChanged(AudioVolumeNotificationData data) => post(() =>
    {
        if (data.Muted == _microphoneMuted)
            return;
        _microphoneMuted = data.Muted;
        onHud(HudState.Microphone(data.Muted));
    });

    private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
    {
        if (e.Flow == DataFlow.Render && e.Role == Role.Multimedia)
        {
            post(() =>
            {
                AttachSpeakers();
                if (_speakers is not null)
                    onHud(HudState.AudioDevice(_speakers.FriendlyName));
            });
        }
        else if (e.Flow == DataFlow.Capture && e.Role == Role.Communications)
        {
            post(AttachMicrophone);
        }
    }
}
