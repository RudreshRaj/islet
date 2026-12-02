# Call panel

A Call tab for checking yourself before or during a call: camera mirror, microphone level, mute and the devices in use.

## What the user sees

- **Call tab** (the camera glyph, last tab).
- **Camera preview:** off until you click **Camera**; then a mirrored live image. **Stop camera** turns it off. The preview only runs while the panel is on screen.
- **Microphone:** the default communications microphone's name with a level meter, and a **Mute / Unmute** button (the same mute as Ctrl+Alt+M).
- **Speakers:** the default output device's name.
- While any app uses the microphone or camera, the island opens on Call instead of Media when you hover it.

## How it works

- `CallService` opens devices only while the panel is visible (`SetVisible`): the meter whenever it is shown, the camera only after the user turns the preview on.
- **Meter:** reads the capture endpoint's peak meter (`AudioMeterInformation.MasterPeakValue`, every 50 ms) instead of opening a capture stream. So there is no microphone consent prompt and Islet never counts as an app using the mic. `AudioPeak.Smooth` (Core) makes the bar rise at once and fall back slowly.
- **Camera:** `MediaCapture` with a frame reader, opened shared and read-only, so it works next to the call app that already owns the camera. Frames arrive as BGRA and are drawn by Skia (`IslandScene.Call.cs`).
- **In call:** `PrivacyService` reads the consent store Windows uses for its own mic and camera indicator and ignores Islet itself. `IslandController.SetInCall` then makes Call the default panel.
- The `webcam` device capability is in `packaging/sparse/AppxManifest.xml`; re-run `scripts\register-package.ps1` after updating so the packaged copy can use the camera ([packaging.md](packaging.md)).

## Key files

- `src/Islet.App/Services/Call/CallService.cs`
- `src/Islet.App/Window/IslandWindow.Call.cs`
- `src/Islet.App/Scene/IslandScene.Call.cs`
- `src/Islet.Core/Audio/AudioPeak.cs`
- `src/Islet.App/Services/Audio/PrivacyService.cs`

## Testing by hand

1. Open the Call tab (`ISLET_PIN_PANEL=Call`). The device names show and no Windows permission prompt appears.
2. Click Camera: the mirrored preview starts (Windows may ask for camera access once). Move to another tab: the camera light goes off.
3. Join a Teams or Zoom test call: hovering the island opens on Call, the meter moves when you speak, and the camera preview works next to the call app.
4. Click Mute and check the mic is muted in Windows Sound settings.

## Known limits

- The meter only moves while some app has the microphone open (for example the call app); on its own it stays flat.
- No device pickers: Windows has no public API to change the default device.
