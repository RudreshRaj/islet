<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/brand/islet-logo-dark.png">
    <img src="assets/brand/islet-logo-light.png" alt="Islet" width="300">
  </picture>
</p>

<p align="center"><b>A dynamic island for Windows.</b><br>
A glass pill at the top of your screen for music, alerts, your clipboard, focus sessions and coding agents, all one hover away.</p>

<p align="center">
  <a href="https://github.com/RudreshRaj/islet/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/RudreshRaj/islet?style=flat-square&color=8b7bff"></a>
  <a href="https://github.com/RudreshRaj/islet/actions/workflows/build.yml"><img alt="Build" src="https://img.shields.io/github/actions/workflow/status/RudreshRaj/islet/build.yml?style=flat-square&label=build"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-5eead4?style=flat-square">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-a78bfa?style=flat-square">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-7dd3fc?style=flat-square"></a>
</p>

<p align="center">
  <img src="assets/video/islet-tour.gif" alt="Islet tour: now playing, tabs, HUDs and the focus timer" width="860"><br>
  <sub><a href="assets/video/islet-tour-music.mp4">Watch the full tour in 1080p with sound</a></sub>
</p>

---

Islet sits at the top-centre of your screen, out of the way until you need it. Point at the top edge and it springs open. Music, a volume change, a finished focus session or a coding agent asking for permission each get their own **live activity** in the island. A full-screen game or presentation hides it.

It's built natively: Direct3D 12 and Skia draw every frame on a composition swap chain behind real backdrop blur. The animations run at the display's refresh rate, and when it's idle it takes almost no CPU.

## Features

<table>
  <tr>
    <td width="50%"><img src="assets/screenshots/media.png" alt="Now playing"></td>
    <td width="50%"><img src="assets/screenshots/today.png" alt="Today"></td>
  </tr>
  <tr>
    <td><b>Now playing</b><br>Artwork, timeline and seek, a live equaliser and synced lyrics, for any app that reports media to Windows (Spotify, browsers, players).</td>
    <td><b>Today</b><br>Clock, your next calendar event, the weather, and a focus timer you can start from the card.</td>
  </tr>
  <tr>
    <td><img src="assets/screenshots/focus.png" alt="Focus timer"></td>
    <td><img src="assets/screenshots/agents.png" alt="Coding agents"></td>
  </tr>
  <tr>
    <td><b>Focus timer</b><br>Pomodoro cycles with any lengths from 1 to 180 minutes, a task name, a daily goal and a seven-day history. It keeps running in the compact island.</td>
    <td><b>Coding agents</b><br>Follow agent sessions live, then allow, deny or answer their questions right from the island, through a local hook endpoint.</td>
  </tr>
  <tr>
    <td><img src="assets/screenshots/clipboard.png" alt="Clipboard history"></td>
    <td><img src="assets/screenshots/shelf.png" alt="File shelf"></td>
  </tr>
  <tr>
    <td><b>Clipboard history</b><br>Searchable history of text, links, colours and images. Click to paste, or press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd>.</td>
    <td><b>File shelf</b><br>Drop files on the island to park them, then drag them out, share or open them later.</td>
  </tr>
  <tr>
    <td><img src="assets/screenshots/notifications.png" alt="Notifications"></td>
    <td><img src="assets/screenshots/controls.png" alt="Controls"></td>
  </tr>
  <tr>
    <td><b>Notifications</b><br>Windows notifications mirrored into the island and grouped by app. Open, dismiss or clear them.</td>
    <td><b>Controls and capture</b><br>Wi-Fi, Bluetooth, sound, mic, power mode, night light, plus screenshot, snip, copy text (OCR) and screen recording with sound.</td>
  </tr>
  <tr>
    <td><img src="assets/screenshots/stats.png" alt="System stats"></td>
    <td><img src="assets/screenshots/notes.png" alt="Notes"></td>
  </tr>
  <tr>
    <td><b>System stats</b><br>CPU, GPU, memory and network graphs, and an FPS counter for games with an optional corner overlay.</td>
    <td><b>Notes and reminders</b><br>Type a note straight into the island. A time in the note sets a reminder.</td>
  </tr>
</table>

<p align="center"><img src="assets/screenshots/launcher.png" alt="Search launcher" width="720"></p>

**Search launcher.** <kbd>Alt</kbd>+<kbd>Space</kbd> opens a centred glass search bar for apps, files, Settings pages and quick sums. Results rank by what you open most.

**And more:**
- **HUDs** for volume, brightness (including external monitors over DDC/CI), mic mute, Caps Lock and power.
- **Privacy dots** when an app uses the camera or microphone.
- **Call panel** with a camera mirror and mic meter.
- **Twitch and YouTube live chat.**
- An optional **glass taskbar** on every display.
- A **video wallpaper**.
- **English and Hindi**.

## Install

1. Download `Islet-win-x64.zip` from the [latest release](https://github.com/RudreshRaj/islet/releases/latest).
2. Extract it anywhere and run `Islet.exe`. Islet then checks for new releases and updates itself from the tray menu.

Or build and install from source:

```powershell
git clone https://github.com/RudreshRaj/islet.git
cd islet
.\scripts\install.ps1 -StartWithWindows   # publish to %LOCALAPPDATA%\Programs\Islet, Start menu shortcut, launch
.\scripts\register-package.ps1            # optional, once: package identity for notifications, calendar and the Wi-Fi list
```

**Requirements:** Windows 10 2004 (build 19041) or later, a Direct3D 12 GPU, and the .NET 10 SDK to build. `.\scripts\uninstall.ps1 -RemoveData` removes it again.

## Use

| | |
|---|---|
| Open the island | Point at the top-centre edge of the screen |
| Search | <kbd>Alt</kbd>+<kbd>Space</kbd> |
| Clipboard history | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> |
| Mute the microphone | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>M</kbd> |
| External monitor brightness | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>PgUp</kbd> / <kbd>PgDn</kbd> |
| Park files | Drag them onto the island |
| Settings | Click the tray icon, or launch Islet again |

<p align="center"><img src="assets/screenshots/settings.png" alt="Settings" width="760"></p>

Settings apply instantly. They're stored in `%APPDATA%\Islet\settings.json`, which you can also edit by hand. Crash logs go to `%LOCALAPPDATA%\Islet\logs`.

## How it's built

| Layer | Choice |
|---|---|
| Runtime | .NET 10, C# |
| Window | Win32 via [CsWin32](https://github.com/microsoft/CsWin32), Windows.UI.Composition for blur and the swap-chain surface |
| Rendering | Direct3D 12 through [Vortice](https://github.com/amerkoleci/Vortice.Windows), [SkiaSharp](https://github.com/mono/SkiaSharp) with HarfBuzz text shaping |
| System | WinRT (media, radios, notifications, OCR, capture), [NAudio](https://github.com/naudio/NAudio) Core Audio, WMI, ETW for FPS |
| Taskbar, settings, launcher | WPF on its own UI thread, [ManagedShell](https://github.com/cairoshell/ManagedShell) for the taskbar |
| Tests | xUnit, more than 300 tests over the platform-free core |

```
src/Islet.Core          Pure logic by feature: island state machine, springs, layout, clipboard, focus timer, launcher ranking, ...
src/Islet.App           The Windows app
  Window/               The island window, one partial per feature (IslandWindow.<Feature>.cs)
  Scene/                Skia drawing, one partial per panel (IslandScene.<Feature>.cs)
  Services/<Feature>/   Windows integrations: Media, Audio, Display, Capture, Clipboard, Agents, Launcher, ...
  Rendering/, Interop/  D3D12 swap-chain renderer and composition interop
  Taskbar/, Launcher/, Settings/, Wallpaper/   WPF windows
  Strings/              User-visible text (English and Hindi)
tests/Islet.Core.Tests  xUnit tests for Core
documentation/          Architecture, one page per feature, roadmap, tool notes
assets/                 Logo, icon sources, screenshots and videos
scripts/                Install, uninstall, register package, release, brand rendering
```

Start with [documentation/architecture.md](documentation/architecture.md). It covers threads, rendering, island state, services, settings and a step-by-step **How to add a feature** guide. Every feature has its own page in [documentation/features](documentation/README.md#features).

```powershell
dotnet build Islet.slnx -c Release
dotnet test
dotnet format Islet.slnx --verify-no-changes
```

## Roadmap

What's done and what's next is in [documentation/ROADMAP.md](documentation/ROADMAP.md). A phone companion app is planned ([documentation/companion-app.md](documentation/companion-app.md)).

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE) © Rudresh Raj
