# Roadmap

Every feature planned for Islet, grouped into milestones in build order.

Legend: `[x]` done · `[ ]` to do · *(MSIX)* needs package identity

## M1 Island shell (done)
- [x] Topmost click-through island window, per-monitor DPI, top-centre of primary monitor
- [x] D3D12 + Skia renderer on a composition swap chain, paced by the frame-latency waitable
- [x] Host backdrop blur clipped to the animated rounded shape
- [x] Spring animation: idle / compact / expanded / HUD / hidden
- [x] Now playing (GSMTC): title, artist, artwork, prev / play-pause / next
- [x] Volume HUD, mic mute hotkey (Ctrl+Alt+M) with HUD
- [x] Auto-hide for fullscreen apps, games and presentations
- [x] Hide when idle: tucks into the top edge, hover the top-centre strip to bring it back
- [x] Tray icon with Quit

## M2 Polish and install (done)
- [x] Artwork that arrives late (browsers) still shows
- [x] Real glass look: lighter tint, edge highlight, album-colour glow
- [x] Media timeline: elapsed / total, live progress bar, click to seek
- [x] Compact mode: artwork + animated equaliser while playing
- [x] App icon (exe + tray)
- [x] Tray menu: Start with Windows toggle, Quit
- [x] Crash log to `%LOCALAPPDATA%\Islet\logs`
- [x] Install / uninstall scripts: self-contained publish, Start menu shortcut

## M3 HUDs (done)
- [x] Replace the Windows volume flyout (own volume keys via low-level keyboard hook)
- [x] Brightness HUD: laptop panel (WMI)
- [x] Brightness for external monitors (DDC/CI, VCP 0x10) from the Quick Settings slider and Ctrl+Alt+PageUp / PageDown on the display under the cursor
- [x] Caps Lock / Num Lock HUD
- [x] Power HUD: charging, unplugged, low battery (20 / 10 / 5 %)
- [x] Audio output device switched HUD
- [x] Privacy dots: orange = microphone, green = camera in use (CapabilityAccessManager registry, stale entries ignored)

## M4 Rules and settings (done)
- [x] Settings file (`%APPDATA%\Islet\settings.json`) with live reload
- [x] Settings window (WPF, Fluent theme): general, glass tint, HUD toggles, mic hotkey, app rules
- [x] Per-app rules: Normal / Slim / Hide
- [x] Choose monitor: primary, or follow the active window
- [x] Launching again while running opens Settings

## M5 Clipboard and shelf (done)
- [x] Clipboard history with types (text, link, colour, path, code, image, files), pin, remove
- [x] Ctrl+Alt+V opens it; arrows + Enter paste into the app you were in; Esc closes
- [x] Private content (password managers) is never recorded; pinned items persist
- [x] "Copied" HUD
- [x] File shelf: drag files onto the island, open, copy all, remove, clear; persists
- [x] Clipboard search (type while the panel is open from Ctrl+Alt+V)
- [x] Drag files out of the shelf
- [x] Share sheet for shelf files (right-click > Share)

## M6 Quick controls (done)
- [x] Controls tab: Wi-Fi, Bluetooth (Windows.Devices.Radios), sound mute, mic mute, power mode (Efficiency / Balanced / Performance), night light (opens Settings), lock, sleep
- [x] Battery and network status line
- [ ] Focus / Do Not Disturb toggle (no public API; WNF state is undocumented)
- [ ] Output device picker (no public API to change the default device)

## M7 System monitor (first pass done)
- [x] Stats tab: CPU, GPU (3D engines via PDH), memory, network down/up, each with a 60-second sparkline
- [x] FPS of the foreground app (ETW DXGI / D3D9 present events via TraceEvent) on the Stats tab, optional corner overlay; hint when the ETW session is not allowed

## M8 Coding-agent panel (done)
- [x] Local HTTP endpoint (localhost:47823) receiving agent hook events; hook setup to copy from Settings
- [x] Live activity: working (compact island), needs input / finished alerts, Agents tab per project
- [x] Click a session to bring its terminal to the front
- [x] Allow / Deny permission requests from the island (the hook is held open until answered)
- [x] Answer multiple-choice questions (AskUserQuestion) from the island

## M9 Media extras (done)
- [x] Synced lyrics (LRCLIB) in the compact island; opt-in (Settings > Media) because it sends the song title to lrclib.net
- [x] Audio visualiser: compact equaliser bars follow the real output (WASAPI loopback, 4 FFT bands), only while visible
- [x] Per-app volume sliders in the taskbar's Quick Settings flyout

## M10 Widgets (first pass done)
- [x] Today tab: clock and date
- [x] Focus timer: Pomodoro cycle (focus, short and long breaks), custom lengths (1–180 min via wheel, steppers, presets or Settings), auto-start, pause / +5 min / skip / reset, task name, Focus view with today's stats and a 7-day chart, survives restarts; compact live activity, chime, notification and alert at each phase end
- [x] Weather for a city set in Settings (Open-Meteo, no key; off until a city is entered)
- [x] Next calendar event (via the M11 sparse package)
- [x] Notes tab with reminders ("in 10m", "at 5pm"); typing is taken through the keyboard hook while the field is active

## M11 Notifications (done)
- [x] Sparse package (self-signed, trusted once) giving the installed app a package identity
- [x] Notification mirroring: other apps' toasts appear in the island
- [x] Next calendar event on the Today tab (Windows appointments store)
- [x] Click a mirrored notification to open its app

## M12 Capture (first pass done)
- [x] Screenshot tile: the island steps aside, the monitor is saved to Pictures\Screenshots and copied
- [x] Snip tile (Windows snipping overlay)
- [x] Copy text: snip an area, on-device OCR (Windows.Media.Ocr) puts the text on the clipboard
- [x] Screen recording to MP4: Record tile, Windows.Graphics.Capture + MediaTranscoder (H.264, hardware encoder), saved to Videos > Islet; red live activity with elapsed time, the island itself kept out of the video
- [x] Record system audio and microphone with the video (WASAPI loopback + capture, mixed to AAC, settings for each)

## M13 Devices (first pass done)
- [x] Bluetooth device batteries (PnP battery property) and XInput controllers: alert on connect and below 15%, Devices list in Quick Settings
- [x] Call panel: camera mirror preview (shared, read-only, only while shown), microphone level meter, mute, microphone and speaker names; the island opens on it while the mic or camera is in use
- [ ] Device pickers in the Call panel (no public API to change the default device)

## M14 Glass taskbar (first pass done)
- [x] Own taskbar window with acrylic blur, pinned apps (User Pinned folder) merged with running windows, active/running indicators
- [x] Click to switch / minimise / cycle windows, middle-click for a new window, right-click to close
- [x] Tray icons (promoted ones on the bar, the rest in an overflow popup), quick-settings button (network, volume, battery), clock, Start, Search, show desktop
- [x] Hide / restore the Windows taskbar safely: clean exit, crash handler, watchdog process when killed, next start
- [x] Follows the Windows taskbar's auto-hide setting
- [x] Floating, centred glass pill sized to its content, anti-aliased curved corners (host-backdrop blur in an owner window)
- [x] Own Quick Settings flyout (Wi-Fi, Bluetooth, power mode, sound, mic, night light, volume and brightness sliders, battery) and calendar flyout, opening right above their buttons
- [x] Pin order from Windows (names located in the Taskband "Favorites" blob)
- [x] Live window previews on hover (DwmRegisterThumbnail), click to switch, close button
- [x] Right-click flyout: recent files (from the app's jump list when it has an AppUserModelID), open, pin / unpin on our bar, close windows
- [x] Drag to reorder icons; order and pin changes saved in `%APPDATA%\Islet\taskbar.json`
- [x] A bar on every display, each listing the windows on its display (tray, quick settings and bell stay on the main one)
- [ ] Jump-list tasks (for example "New incognito window"): no API reads them

## M15 Desktop (first pass done)
- [x] Video wallpaper behind the desktop icons (WPF MediaElement, muted, looping; WorkerW / 24H2 Progman layering), normal wallpaper restored when turned off
- [x] Pause while a game or full-screen app is in front

## M16 Phone and streams
The companion is planned in [companion-app.md](companion-app.md) and deferred for now.
- [ ] Phone companion (Expo) with QR pairing over LAN, send files
- [x] Twitch / YouTube live chat in the island (Twitch anonymous over IRC; YouTube through the Data API with the user's key; see [features/live-chat.md](features/live-chat.md))

## M17 Distribution
- [x] Auto-update from GitHub releases (scripts/release.ps1, in-app updater; see [features/packaging.md](features/packaging.md))
- [x] Localisation: English and Hindi, Language setting, resource consistency tests (see [features/localisation.md](features/localisation.md))

## M18 Search launcher (first pass done)
- [x] Alt+Space (falls back to Ctrl+Alt+Space when taken) opens a glass search bar centred on the display under the cursor
- [x] Apps from the Start menu (classic and Store), indexed files and folders in the user profile, common Settings pages, quick sums
- [x] Ranking: prefix, word start, initials, substring, letters in order; apps first, a few places kept for files; boosted by launch history
- [x] Recent launches before typing; Enter opens, Ctrl+Enter shows a file in Explorer (see [features/launcher.md](features/launcher.md))
- [ ] Search inside file contents, and files outside the user profile
