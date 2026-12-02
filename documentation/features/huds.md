# HUDs

Short pop-ups in the island (1.5 s by default) for system changes. They show even while the island is tucked or slim, but not while it is hidden for a full-screen app.

## What the user sees

| HUD | Trigger | Source |
|---|---|---|
| Volume | Volume keys or any volume change | `AudioService` (Core Audio endpoint volume through NAudio) |
| Microphone | Mic mute toggled, including Ctrl+Alt+M | `AudioService`, `HotkeyService` |
| Brightness | Brightness keys, slider or auto-brightness on a laptop panel; Ctrl+Alt+PageUp / PageDown on any display | `BrightnessService` (WMI brightness events), `DisplayBrightness` (DDC/CI) |
| Caps Lock / Num Lock | Key toggled | `KeyboardHookService` |
| Power | Plugged in or unplugged; battery at 20, 10 and 5 %; Bluetooth device connected or low | `IslandWindow.OnPowerChanged`, `PowerRules`, `DeviceBatteryService` |
| Audio output | Default speakers or headphones changed | `AudioService` |
| Copied | Something copied (not our own writes) | `IslandWindow.Clipboard.cs` |
| Notification, agent, timer | See [notifications.md](notifications.md), [agents.md](agents.md), [widgets.md](widgets.md) | |

With "Replace the Windows volume pop-up" on, the low-level keyboard hook swallows the volume keys and changes the volume itself, so the Windows flyout does not appear.

**External monitor brightness** (`DisplayBrightness`): external monitors are driven over DDC/CI (VCP code 0x10), the built-in panel through WMI. Ctrl+Alt+PageUp / PageDown step the display under the cursor by 10 % (snapping to the 10 % grid) and show the brightness HUD; the taskbar Quick Settings slider drives the display the bar is on. DDC is a slow bus, so every call runs on one background queue and only the latest level per monitor is written. Monitors that do not answer DDC are skipped.

**Privacy dots** (`PrivacyService`): an orange dot in the pill while an app uses the microphone, green for the camera. They read the same consent-store data Windows uses for its own indicator, ignoring Islet itself (the Call panel camera preview).

## Key files

- `src/Islet.Core/Audio/HudState.cs` (kinds and factories)
- `src/Islet.Core/Rules/PowerRules.cs`, `PrivacyState.cs`
- `src/Islet.App/Services/Audio/AudioService.cs`, `PrivacyService.cs`
- `src/Islet.App/Services/Display/BrightnessService.cs`, `DisplayBrightness.cs`; `src/Islet.Core/Display/BrightnessLevel.cs`
- `src/Islet.App/Services/Input/HotkeyService.cs`, `KeyboardHookService.cs`
- `src/Islet.App/Window/IslandWindow.cs` (`ShowHud`, `OnKeyDown`, `OnKeyUp`, `OnPowerChanged`)

## Settings

- **Alerts and notifications > Pop-ups:** one toggle per HUD, plus "Replace the Windows volume pop-up".
- **Keys:** the microphone mute shortcut and the brightness up / down shortcuts (default Ctrl+Alt+PageUp / PageDown).
- **Island:** Privacy dots.

## Testing by hand

Press the volume keys, Caps Lock and Ctrl+Alt+M (check in Windows Sound settings that the mic really mutes). Then unplug the charger, switch the output device and copy some text.

## Known limits

- External monitor brightness needs DDC/CI; some monitors ignore it or need it turned on in their own menu.
- The mic shortcut does nothing if another app already owns the combination.
