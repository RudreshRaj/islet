# Glass taskbar

An optional replacement for the Windows taskbar: a shorter, centred, rounded glass pill floating above the bottom edge.

## What the user sees

Left to right:
- **Start, Search, Task view.**
- **Apps:** pinned and running apps in the Windows pin order. Running apps get an indicator bar, and badges from apps (unread counts) show on the icon.
  - Click to open, switch to or minimise. Middle-click starts a new instance.
  - Hover for live window previews, each with a close button.
  - Right-click for a flyout: the app's recent files (when Windows keeps them for that app), Open, Pin or Unpin on this bar, and Close window(s).
  - Press an icon and move it sideways to drag it to a new place. The order is saved.
- **Tray:** icons promoted in Windows' own settings; the rest are behind the overflow arrow.
- **Quick settings button** (network, volume and battery glyphs) opens a flyout right above the button:
  - tiles for Wi-Fi, Bluetooth, power mode, sound, mic and night light; the Wi-Fi arrow opens a network list with connect and password;
  - volume and brightness sliders and per-app volume;
  - Bluetooth device batteries and a link to the full Windows Quick Settings.
- **Clock** opens a month calendar flyout.
- **Bell** shows the notification count and opens the island's Notifications tab.

Right-click empty space on the bar for: Show desktop, Task Manager, Islet settings, and "Use the Windows taskbar".

**Other displays:** with "Show on all displays" on, every monitor gets its own pill with Start, search, task view, the clock, the pins and the windows open on that monitor. The tray, quick settings and the bell stay on the main display.

The bar follows the Windows taskbar's auto-hide choice. With auto-hide it slides away and comes back when the pointer touches the bottom edge near the middle. Without auto-hide it reserves its strip, so maximised windows stop above it. It hides for full-screen apps (the same rule as the island). Flyouts close on a click anywhere outside.

## How it works

- `TaskbarHost` (WPF thread) creates ManagedShell's `ShellManager`, which provides tasks, tray icons and the appbar. It then hides the Windows taskbar and shows `TaskbarWindow`.
- **Hiding the Windows taskbar** (`TaskbarGuard`):
  - The Windows taskbar gets an empty window region and auto-hide. It stays a live window, so touchpad gestures such as the four-finger swipe for Task View keep working.
  - A 1-second timer re-hides it if Explorer restores the shape.
  - Restore is guaranteed by a marker file. It is cleared on a clean exit, by the crash handler, by the watchdog process (`Islet.exe --taskbar-watchdog <pid>`) when the app is killed, or on the next start.
- **Glass:** `GlassWindow` is a click-through owner window under the bar. It draws the host-backdrop blur with an anti-aliased rounded clip.
- **Pins:** read from `%APPDATA%\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar`, ordered with the `Taskband\Favorites` registry blob (`TaskbarModel.OrderPins`). `TaskbarModel.Build` merges pins and windows into entries; `TaskbarModel.Click` decides launch, activate or minimise.
- **Other displays:** `TaskbarHost` keeps one extra `TaskbarWindow` per secondary screen, matched by device name (monitor handles are reissued when displays change) and rebuilt on `SystemEvents.DisplaySettingsChanged`. Each bar filters windows to its own monitor; a window moved to another display changes bars within about a second.
- **Recent files** (`JumpLists`): read through the documented `IApplicationDocumentLists`, keyed by the app's AppUserModelID from the pinned shortcut or the window. Recent items first, frequent items if there are none. Apps without an explicit ID (Command Prompt, many older Win32 apps) have no list. Jump-list tasks such as "New incognito window" cannot be read by other apps (`ICustomDestinationList` is write-only), so they are not shown.
- **Order and pins on this bar** (`TaskbarLayoutStore`): saved in `%APPDATA%\Islet\taskbar.json`, merged with the Windows pin order. The Windows pins are never changed, so switching back to the Windows taskbar shows exactly what it showed before. Unpinning a Windows pin only hides it on this bar.
- **Drag to reorder** (`TaskbarWindow.Reorder.cs`): the list captures the mouse once the press moves sideways, so the drop is not also a click.
- **Flyouts:** open above their buttons rather than at the far right like Windows. A 40 ms timer watches for clicks outside and closes them.
- **Wi-Fi list:** `Windows.Devices.WiFi` (needs identity with the `wiFiControl` and `location` capabilities).
- **Per-app volume:** `AppVolume` over NAudio audio sessions.

## Key files

- `src/Islet.App/Taskbar/TaskbarHost.cs`, `TaskbarGuard.cs`, `GlassWindow.cs`
- `src/Islet.App/Taskbar/TaskbarWindow.xaml` and the partials: `.xaml.cs` (apps, tray, clock), `.Placement.cs` (position, auto-hide, appbar), `.Flyouts.cs` (quick settings, calendar), `.Wifi.cs`, `.Previews.cs`, `.JumpList.cs` (right-click flyout), `.Reorder.cs` (drag)
- `src/Islet.App/Taskbar/JumpLists.cs`, `TaskbarLayoutStore.cs`
- `src/Islet.App/Taskbar/AppVolume.cs`
- `src/Islet.Core/Taskbar/TaskbarModel.cs`
- Library notes: [../tools/managedshell.md](../tools/managedshell.md)

## Settings

- Taskbar > Glass taskbar (also in the tray menu). Turning it off or quitting brings the Windows taskbar back.
- Taskbar > Show on all displays (`TaskbarAllDisplays`, on by default).

## Testing by hand

- Turn it on. Check that pins and running apps match the Windows order, and that click, minimise, previews and right-click work.
- Open Quick settings and the calendar: both open above their buttons, and close on an outside click.
- With a maximised Chrome window, the bar still shows. With an F11 video, it hides.
- Do a four-finger swipe up: Task View opens.
- With a second display connected, each display has a bar with its own windows. Disconnect and reconnect it: the bar comes back.
- Right-click Chrome or VS Code: recent files are listed. Pin and unpin something and check every bar updates.
- Drag an icon to a new place, restart the app and check the order stayed.
- `ISLET_OPEN_FLYOUT=quick|wifi|calendar` opens a flyout at start.

## Known limits

- Full-screen hiding only applies to the main display's bar (it comes from the island's check of its own display).
- Recent files open with the file's default app, which may not be the app whose list they came from.
- Some apps' badges (for example WhatsApp) may not appear if they use a different badge mechanism.
