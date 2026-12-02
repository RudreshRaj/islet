# Quick controls and capture

The Controls tab in the expanded island: a grid of tiles with battery and network status.

## What the user sees

| Tile | Does |
|---|---|
| Wi-Fi, Bluetooth | Turn the radio on or off |
| Sound, Microphone | Mute or unmute the default speakers or mic |
| Power mode | Cycle Best efficiency → Balanced → Best performance (Windows 11 power-mode overlay) |
| Night light | Opens its Windows settings page (there is no public API to toggle it) |
| Lock, Sleep | Lock the PC; sleep after the island closes |
| Screenshot | Full screenshot of the island's monitor: saved to `Pictures\Screenshots` and copied |
| Snip | Opens the Windows snipping overlay (`ms-screenclip:`) |
| Copy text | Snip an area; the text in it is recognised on this PC and copied |
| Record | Records the island's monitor to an MP4 in `Videos\Islet`; click again (or the red bar) to stop |

While recording, the island stays out as a red "Recording 0:42" bar, even with "Stay hidden" on. Hovering opens Controls, where the tile reads "Stop" with the elapsed time; clicking the bar also stops. The island itself is kept out of the video.

The header shows the battery percentage and charging state, plus the network name.

## How it works

- `QuickControlsService` reads radios with `Windows.Devices.Radios`, the network name with `NetworkInformation` and the power mode with `PowerGetEffectiveOverlayScheme` / `PowerSetActiveOverlayScheme`. It refreshes when the network changes and when the tab opens.
- `ControlsState` (Core) is the snapshot the tiles are drawn from; unavailable tiles are dimmed.
- `CaptureService.Screenshot` copies the monitor's physical pixels; the island hides itself for the shot. `RecognizeAsync` runs `Windows.Media.Ocr` in the user's language.
- **Recording** (`ScreenRecorder`): Windows.Graphics.Capture frames of the monitor are copied into textures we own and fed through a `MediaStreamSource` to `MediaTranscoder`, which writes H.264 MP4 at 60 fps (the hardware encoder when there is one). Capture only delivers frames when the screen changes, so the last frame is repeated during still periods and the video keeps real time. `SetWindowDisplayAffinity` keeps the island out of the capture. `IslandController.SetRecording` keeps the compact bar out and makes Controls the default tab.
- **Recording sound** (`RecordingAudioSource`, Core `RecordingAudio`): WASAPI loopback of the speakers and, if enabled, the default communications microphone. Each packet is converted to 48 kHz stereo and placed on a timeline by its arrival time (`AudioMixBuffer`), so quiet stretches (loopback sends nothing while nothing plays) become silence and the encoder can start late without shifting the sound. The mix goes into the same `MediaStreamSource` as 20 ms PCM blocks and is encoded to AAC 192 kbit/s. Video and audio share one clock origin.
- Copy text: the window starts the snip and arms a 1-minute window. The next image that lands on the clipboard goes through OCR, and the text replaces it on the clipboard.

## Key files

- `src/Islet.Core/Controls/QuickControls.cs`
- `src/Islet.App/Services/Shell/QuickControlsService.cs`
- `src/Islet.App/Services/Capture/CaptureService.cs`, `ScreenRecorder.cs`, `RecordingAudioSource.cs`; `src/Islet.App/Interop/CaptureInterop.cs`
- `src/Islet.Core/Recording/RecordingAudio.cs` (PCM decoding, resampling, the mix timeline)
- `src/Islet.App/Window/IslandWindow.Controls.cs`, `IslandWindow.Recording.cs`
- `src/Islet.App/Scene/IslandScene.Controls.cs`

The taskbar's Quick Settings flyout has its own tiles and sliders; see [taskbar.md](taskbar.md).

## Settings

Settings > Media and widgets > Screen recording: "Record system sound" (on by default) and "Record microphone" (off by default). The microphone needs the package's `microphone` capability; Windows asks for access the first time.

## Testing by hand

Open the Controls tab (`ISLET_PIN_PANEL=Controls`), toggle Bluetooth and check Windows Settings agrees. Then take a screenshot and use Copy text on a paragraph of a web page. Record a few seconds with a still screen and some movement, stop, and play the file from `Videos\Islet`: the length matches and the island is not in it. Play a video while recording and check the sound lines up; turn on Settings > Media and widgets > Record microphone and speak.

## Known limits

- Toggling Wi-Fi and Bluetooth needs the package identity (`radios` capability) on some machines.
- There is no Focus / Do Not Disturb toggle: Windows has no public API for it.
- There is no output device picker: Windows has no public API to change the default device.
- Windows draws a yellow border around the monitor while recording; the switch that hides it is not in the Windows version the app targets.
- The microphone is the default communications device; there is no picker.
