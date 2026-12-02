# Architecture

Islet is one Windows desktop process built from two projects:

| Project | What it holds | Rule |
|---|---|---|
| `src/Islet.Core` | Island state machine, springs, layout and hit-testing, rules, clipboard history, agent sessions, notification grouping, stats history, timers, settings model | Pure C#, no OS calls. Everything here is unit-tested in `tests/Islet.Core.Tests` |
| `src/Islet.App` | The Windows host: island window, renderer, services that talk to Windows, the WPF taskbar and settings window | Thin: reads Windows, feeds Core, draws what Core decides |

## Overview

```
                        ┌────────────────────── Islet.exe ──────────────────────┐
                        │                                                              │
 Windows events ──────► │  Services/<feature>/        (worker threads, callbacks)      │
 (GSMTC, Core Audio,    │        │ Post(...)                                           │
  WMI, hooks, toasts,   │        ▼                                                     │
  agent HTTP hooks)     │  IslandWindow (island thread: Win32 loop + DispatcherQueue)  │
                        │        │ updates          ┌───────────────────────────┐      │
                        │        ├────────────────► │ Core: IslandController    │      │
                        │        │                  │ (mode, panel, springs)    │      │
                        │        │ ◄─── Width/Height/Mode/Hud ──────────────────┘      │
                        │        ▼                                                     │
                        │  IslandScene (Skia) ──► GpuRenderer (D3D12 swap chain)       │
                        │        └──► Composition tree: backdrop blur + swap chain     │
                        │                                                              │
                        │  WpfHost thread (STA): TaskbarHost/TaskbarWindow,            │
                        │  GlassWindow, flyouts, SettingsWindow, WallpaperHost         │
                        └──────────────────────────────────────────────────────────────┘
   settings.json ◄──── SettingsStore (file watch) ────► ApplySettings on the island thread
```

## Startup

`src/Islet.App/Program.cs`:

1. Two special command lines exit early: `--taskbar-watchdog <pid>` (see Taskbar) and `--apply-update <dir> <pid>` (see Updates).
2. A single-instance mutex. Launching again posts `OpenSettingsMessage` to the running island, which opens Settings.
3. `TaskbarGuard.RestoreIfMarked()` puts the Windows taskbar back if a previous run was killed while it was hidden.
4. OLE is initialised (drag and drop onto the island), a `DispatcherQueue` is created for the thread (Windows.UI.Composition needs one), then `IslandWindow.Run()` runs the message loop until Quit.

## Threads

| Thread | Runs | Notes |
|---|---|---|
| Island thread (main, STA) | `IslandWindow`: Win32 message loop, rendering, all Core state | The only thread that touches `IslandController` and the scene |
| WPF thread (STA) | `WpfHost` in `Settings/SettingsUi.cs`: taskbar, glass, flyouts, search launcher, settings window, video wallpaper | Has an `Application` object because ManagedShell expects `Application.Current`. Its own thread so WPF input never depends on the island's custom loop |
| Workers | Service callbacks (Core Audio, WMI, ETW, timers, sockets, WinRT events) | Never touch state directly; they call `Post(...)`, which queues work on the island thread |

Cross-thread calls go one way each: services → island via `Post` (`DispatcherQueue.TryEnqueue`), island → WPF via `WpfHost.Dispatcher.BeginInvoke` (for example `TaskbarHost.SetFullScreen`).

## The island window

Files: `src/Islet.App/Window/IslandWindow*.cs`, `Rendering/GpuRenderer.cs`, `Interop/CompositionInterop.cs`, `Scene/IslandScene*.cs`.

- **Window.** A borderless top-most tool window (`WS_EX_NOREDIRECTIONBITMAP`, no-activate) sized to the largest island canvas and centred at the top of the chosen monitor (`PlaceWindow`). It never takes focus, so typing and pasting stay in the user's app.
- **Composition tree.** Root → backdrop `SpriteVisual` with a `HostBackdropBrush` (the blur), clipped to a rounded rectangle that follows the island → content `SpriteVisual` whose surface is the D3D12 swap chain. `DWMWA_USE_HOSTBACKDROPBRUSH` must be on, or the blur renders black.
- **Drawing.** `IslandScene` draws the island with SkiaSharp on the GPU (Direct3D 12 backend via Vortice). One partial per panel: `IslandScene.Agents.cs`, `.Controls.cs`, `.Notifications.cs`, `.Stats.cs`, `.Today.cs`, `.Panels.cs`.
- **Frame pacing.** `Run()` waits on the swap chain's frame-latency waitable object only while something changes (`_dirty` or a spring is moving). Otherwise it sleeps until the next deadline (HUD timeout, hover delay, live-activity tick). An idle island uses no CPU.
- **Hit area.** `SetWindowRgn` limits the window to the island's rounded shape, so clicks outside pass through to the windows below. A thin strip at the top edge (`IslandLayout.RevealZone`) always stays in the region; that is how a tucked island comes back on hover.
- **Displays.** `WM_DISPLAYCHANGE` and `WM_DPICHANGED` re-place the window. Monitor handles go stale when displays change, so `PlaceWindow` falls back to the primary monitor when `GetMonitorInfo` fails.

## Island state (Core)

`src/Islet.Core/Island/`:

- `IslandController` owns the mode, the open panel, the HUD and four springs (width, height, corner radius, expansion). The window calls `Update(now)` every frame.
- `IslandLayout` gives the shape for each mode and panel, every rectangle inside the island, and `HitTest` (which control is under the pointer). The scene draws from the same rectangles, so drawing and clicking always agree.

Modes (`IslandMode`), resolved in this order: the first that applies wins.

| Order | Mode | When |
|---|---|---|
| 1 | Hidden | A full-screen app or a "hide" app rule is in front (`SetOccluded`) |
| 2 | Hud | A HUD is showing (volume, copied, agent, notification, ...) |
| 3 | Slim | A "slim" app rule is in front |
| 4 | Expanded | Hovered, in the short collapse delay after hover, or pinned (keyboard, taskbar bell, file drag) |
| 5 | Tucked | "Stay hidden" is on: zero height, only the reveal strip |
| 6 | Compact | Media playing, an agent working or a timer running (a screen recording is Compact even before "Stay hidden") |
| 7 | Idle | Otherwise: the small pill |

Panels (`IslandPanel`, ten tabs): Media, Notifications, Today, Notes, Clipboard, Shelf, Controls, Stats, Agents, Call, plus Chat while a stream chat is set up. Focus (the focus timer's view, opened from the Today card) is a panel without a tab. Leaving Expanded resets to the default panel: Controls while recording, Call while the mic or camera is in use, Chat while a chat is live, Focus while the timer runs and no media plays, otherwise Media.

## Services and window partials

Each feature has a service folder and an island-window partial that wires it up:

| Feature | Services (`src/Islet.App/Services/`) | Window partial (`src/Islet.App/Window/`) |
|---|---|---|
| Media | `Media/MediaService.cs`, `AudioVisualizer.cs`, `LyricsService.cs` | `IslandWindow.cs` |
| Volume, mic, privacy dots | `Audio/AudioService.cs`, `PrivacyService.cs` | `IslandWindow.cs` |
| Brightness (laptop panel and external monitors) | `Display/BrightnessService.cs`, `DisplayBrightness.cs` | `IslandWindow.cs` (`StepBrightnessAsync`) |
| Keys | `Input/HotkeyService.cs`, `KeyboardHookService.cs` | `IslandWindow.cs` (`OnKeyDown`) |
| Clipboard and shelf | `Clipboard/ClipboardService.cs`, `PasteService.cs`, `ShelfDropTarget.cs`, `ShelfDragSource.cs` | `IslandWindow.Clipboard.cs` |
| Controls | `Shell/QuickControlsService.cs` | `IslandWindow.Controls.cs` |
| Screenshot, Copy text, recording | `Capture/CaptureService.cs`, `ScreenRecorder.cs` | `IslandWindow.Controls.cs`, `IslandWindow.Recording.cs` |
| Call panel | `Call/CallService.cs` | `IslandWindow.Call.cs` |
| Notes and reminders | (Core only: `Notes/NoteBook.cs`) | `IslandWindow.Notes.cs` |
| Coding agents | `Agents/AgentHookServer.cs`, `AgentHooks.cs` | `IslandWindow.Agents.cs` |
| Notifications | `Notifications/NotificationMirror.cs`, `OwnToast.cs`, `PackageIdentity.cs` | `IslandWindow.Panels.cs` |
| Stats, FPS, device batteries, full-screen detection | `System/SystemStatsService.cs`, `FpsService.cs`, `FpsOverlay.cs`, `DeviceBatteryService.cs`, `OcclusionService.cs` | `IslandWindow.Panels.cs`, `IslandWindow.Widgets.cs` |
| Weather, calendar | `Widgets/WeatherService.cs`, `CalendarReader.cs` | `IslandWindow.Widgets.cs` |
| Focus timer (Today card and Focus view) | none (Core `FocusTimer`, `FocusHistory`) | `IslandWindow.Focus.cs` |
| Live chat | `Streams/ChatService.cs` | `IslandWindow.Chat.cs` |
| Search launcher (a WPF window: [features/launcher.md](features/launcher.md)) | `Launcher/AppCatalog.cs`, `FileSearch.cs` | `IslandWindow.Launcher.cs` (shortcut only) |
| Tray, startup, updates | `Shell/TrayIcon.cs`, `StartupRegistration.cs`, `UpdateService.cs` | `IslandWindow.cs` |

`IslandWindow.Panels.cs` holds what all panels share: scroll, hover and selection state, the `PanelView` snapshot passed to the scene, click, right-click and wheel routing, and pinning.

All services share the namespace `Islet.App.Services`; the folders are for reading, not for namespaces.

## Settings

- `AppSettings` (Core) is an immutable record with defaults; `SettingsSerializer` reads and writes JSON and tolerates bad input.
- `SettingsStore` (App) keeps `%APPDATA%\Islet\settings.json`. A `FileSystemWatcher` reloads it (debounced), so edits by hand apply live, just like changes from the settings window.
- `SettingsStore.Changed` → `Post(ApplySettings)` on the island thread. `ApplySettings` pushes each value to its owner: hotkeys, occlusion rules, taskbar on/off, wallpaper, FPS, updates, agent server, weather city.
- `ApplySettings` first calls `Loc.Apply(settings.Language)`, so island text switches language on the next frame ([features/localisation.md](features/localisation.md)).
- `Settings/SettingsWindow.xaml` is a WPF window on the WPF thread: a sidebar of sections, each row a title, a one-line description and a toggle. It saves through the same `SettingsStore`.

## Taskbar

Files: `src/Islet.App/Taskbar/`. Details in [features/taskbar.md](features/taskbar.md).

- `TaskbarHost` turns the glass taskbar on and off on the WPF thread. It uses ManagedShell (`ShellManager`) for tasks, tray icons and the appbar.
- `TaskbarWindow` is the floating pill (WPF). `GlassWindow` is a separate click-through window underneath that draws the blur with Windows.UI.Composition. A composition target on the WPF window itself would cover WPF's content.
- `TaskbarGuard` hides the Windows taskbar by giving it an empty window region, so it stays alive and touchpad gestures keep working. It writes a marker file first. Whoever finds the marker restores the taskbar: a clean exit, the crash handler, the watchdog process (`--taskbar-watchdog`, started with the taskbar, waits for our process to die) or the next start.
- Full-screen detection comes from the island's `OcclusionService`, so the bar and the island agree on what counts as full screen.

## Package identity

A sparse package (`packaging/sparse/AppxManifest.xml`, registered by `scripts/register-package.ps1`) gives the normal, unpackaged install a package identity. That unlocks the notification listener, the appointments store, the Windows notification sender and the Wi-Fi/radio APIs. `PackageIdentity.Present` tells code whether it is running with identity; features that need it show a hint instead when it is missing. See [features/packaging.md](features/packaging.md).

## Updates

`Services/Shell/UpdateService.cs` checks the GitHub releases of the repository, downloads a newer zip into `%LOCALAPPDATA%\Islet\updates\<tag>` and offers "Restart to update" in the tray menu. The new exe runs with `--apply-update`: it waits for the old process to exit, copies itself over the install and relaunches. Development builds never update. Releases are made with `scripts/release.ps1`. See [features/packaging.md](features/packaging.md).

## Logs and data

| Path | What |
|---|---|
| `%APPDATA%\Islet\settings.json` | Settings |
| `%APPDATA%\Islet\clipboard.json`, `shelf.json` | Pinned clipboard items, shelf files |
| `%APPDATA%\Islet\launcher.json` | Search launcher history (recent results and how often each was opened) |
| `%LOCALAPPDATA%\Islet\logs` | Crash and warning log (`CrashLog.cs`) |
| `%LOCALAPPDATA%\Islet\signing` | Self-signed certificate for the sparse package |
| `%LOCALAPPDATA%\Programs\Islet` | Installed app |

## How to add a feature

1. **Core model and tests.** Put the logic (state, parsing, rules) in `src/Islet.Core/<Feature>/` with no OS calls, and add tests in `tests/Islet.Core.Tests`.
2. **Service.** Wrap the Windows API in `src/Islet.App/Services/<Feature>/`. Take a callback in the constructor and call it from any thread; never touch island state directly.
3. **Window partial.** Add `Window/IslandWindow.<Feature>.cs`: create the service (in `InitPanels` or the constructor), `Post` its results, keep the state, dispose it in `DisposePanels`/`Dispose`. Add the state to `PanelView` if the scene needs it.
4. **Layout and hit-testing.** If it has a panel, add an `IslandPanel` value, its shape in `IslandLayout.For`, rectangles and `HitKind`s, and handle clicks in `OnPanelClick`. Test the layout (it must fit the canvas).
5. **Drawing.** Add `Scene/IslandScene.<Feature>.cs` and call it from the panel switch. Put every user-visible string in `Strings/Strings.resx` and its translations, and use `Strings.X` (see [features/localisation.md](features/localisation.md)).
6. **Setting.** Add the property with a default to `AppSettings`, apply it in `ApplySettings`, and add a row to the right section in `Settings/SettingsWindow.xaml(.cs)` (title, one-line description, toggle).
7. **Docs.** Add `documentation/features/<feature>.md` (what the user sees, how it works, files, settings, testing, limits). Link it from `documentation/README.md` and tick it in `ROADMAP.md`.
8. **Check.** `dotnet build Islet.slnx -c Release`, `dotnet test`, `dotnet format Islet.slnx --verify-no-changes`, then run it.

## Developer switches

| Variable | Effect |
|---|---|
| `ISLET_PIN_PANEL=<IslandPanel>` | Opens that island panel at start, without hovering |
| `ISLET_OPEN_FLYOUT=quick\|wifi\|calendar` | Opens that taskbar flyout at start |
| `ISLET_OPEN_LAUNCHER=<query>` | Opens the search launcher with that query at start |
| `ISLET_SETTINGS_PAGE=<index>` | Opens the settings window on that sidebar page (0 = General) |
| `ISLET_DEMO=1` | Demo mode: sample data in every panel (media, notifications, clipboard, shelf, notes, agents, Today, focus, chat). Live sources are ignored and nothing is saved, so screenshots show no personal data. The glass taskbar stays out instead of auto-hiding |
| `ISLET_DEMO=tour` | Demo mode plus a 57-second loop through compact media, every tab, the volume and microphone HUDs and an agent alert, for recording. The glass taskbar is off during the tour |
| `ISLET_DEMO_STAGE=1` | With demo mode, a plain gradient window covers the primary display behind the island and taskbar, so the glass and recordings have a clean background |

Demo mode lives in `Window/IslandWindow.Demo.cs`. The images and videos in `assets/` were captured with it: start the app with `ISLET_DEMO=tour` and `ISLET_DEMO_STAGE=1`, then record the primary display (for example `ffmpeg -f gdigrab -framerate 30 -draw_mouse 0 -i desktop`).
