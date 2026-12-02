# The island

A glass pill at the top-centre of the screen. It grows into a card on hover, shows live activities while something is going on, and steps aside for full-screen apps.

## What the user sees

| State | Looks like | When |
|---|---|---|
| Tucked | Nothing; a thin invisible strip at the top edge | "Stay hidden" is on (default). Pointing at the top-centre edge brings the card out |
| Idle | Small pill, 200 × 32 | "Stay hidden" off and nothing going on |
| Compact | Wider pill, 280 × 34, with artwork and equaliser, agent progress, timer or recording | Media playing, an agent working or a timer running ("Stay hidden" off); a screen recording (always) |
| Expanded | 420-wide card with tabs | Hover, or opened from the keyboard, the taskbar bell or a file drag |
| HUD | 300 × 40 pop-up | Volume, brightness, copied, notification, agent alert, ... (shows even when tucked) |
| Slim | 120 × 20 bar | A "slim" app rule is in front |
| Hidden | Gone | A full-screen app, presentation or a "hide" app rule is in front |

Tabs in the expanded card: Media, Notifications, Today, Notes, Clipboard, Shelf, Controls, Stats, Agents, Call. The card opens on Media, on Call while the mic or camera is in use, and on Controls while recording. The card collapses 250 ms after the pointer leaves.

## How it works

- `IslandController` decides the mode from its inputs (hovered, pinned, HUD, media, agent, timer, auto-hide, occluded, slim) in a fixed priority order, listed in [../architecture.md](../architecture.md#island-state-core). Shape changes animate with springs (`Spring.cs`).
- `IslandLayout` holds every size and rectangle, and the hit-test. Drawing (`Scene/`) and clicking use the same rectangles.
- The window's hit area (`SetWindowRgn`) is the island's shape plus the reveal strip, so everything else is click-through.
- **Full-screen detection** (`OcclusionService` + `OcclusionRules`): it listens for foreground and location changes (`SetWinEventHook`). The island hides when Windows reports a D3D full-screen app or presentation mode (`SHQueryUserNotificationState`), or when the foreground window covers the island's monitor and has no title bar. Maximised windows have a title bar, so they don't count.
- **App rules**: when the foreground process matches a rule, the island hides or goes slim. HUDs still appear.
- **Monitor**: the primary display, or the display of the active window (it follows the foreground window). After displays are added or removed, the window re-finds its monitor.

## Key files

- `src/Islet.Core/Island/IslandController.cs`, `IslandLayout.cs`, `IslandMode.cs`, `Spring.cs`
- `src/Islet.Core/Rules/OcclusionRules.cs`
- `src/Islet.App/Window/IslandWindow.cs` (window, loop, region, placement)
- `src/Islet.App/Services/System/OcclusionService.cs`
- `src/Islet.App/Scene/IslandScene.cs`

## Settings

- **General:** Stay hidden, Open on hover, Hide in full screen.
- **Island:** Display, Glass tint, Privacy dots.
- **App rules:** Hide or Slim per process.

## Testing by hand

- Point at the top-centre edge: the card slides out, and tucks away after you leave.
- Press F11 in a browser: the island hides; leave full screen and it returns. A maximised window must not hide it.
- Add an app rule for `notepad` set to Slim, then focus Notepad: you get the slim bar.
- `ISLET_PIN_PANEL=Stats` opens a tab without hovering.

## Known limits

- Exclusive full-screen games draw over every window anyway.
- The glass needs Windows transparency effects on; otherwise the backdrop is solid.
