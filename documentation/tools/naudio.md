# NAudio.Wasapi

- Repo: https://github.com/naudio/NAudio
- Core Audio endpoint volume (underlying API): https://learn.microsoft.com/windows/win32/api/endpointvolume/nn-endpointvolume-iaudioendpointvolume

## How it is used (`Services/AudioService.cs`)

- `MMDeviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)` for the speakers and `(DataFlow.Capture, Role.Communications)` for the microphone.
- `AudioEndpointVolume.OnVolumeNotification` drives the HUD (`MasterVolume`, `Muted`).
- Microphone mute toggle (Ctrl+Alt+M): `AudioEndpointVolume.Mute = !Mute`.
- `MMDeviceEnumerator.CreateNotificationClient(false)` gives `DefaultDeviceChanged` events; the service re-attaches on the UI thread.

## Project notes

- NAudio 3.x made `IMMNotificationClient` internal. Use `CreateNotificationClient` and its events instead of implementing the interface.
- Volume callbacks come on a Core Audio worker thread; HUD updates are posted to the UI thread.
- Mic mute affects the default *communications* capture device, the same one Windows' mic indicator uses.
