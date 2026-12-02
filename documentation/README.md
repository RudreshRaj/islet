# Documentation

## Start here

| Page | What it covers |
|---|---|
| [architecture.md](architecture.md) | How the app is put together: projects, threads, rendering, island state, services, settings, taskbar, identity, updates, and how to add a feature |
| [SETUP.md](SETUP.md) | Runbook: every command used to create the repository, in order |
| [ROADMAP.md](ROADMAP.md) | Every planned feature by milestone, with status |
| [branding.md](branding.md) | Logo, icon, banners, palette, screenshots, and how to regenerate them |

## Features

| Page | Feature |
|---|---|
| [features/island.md](features/island.md) | Modes, hover and stay hidden, full-screen hiding, app rules, monitor |
| [features/huds.md](features/huds.md) | Volume, mic, brightness (laptop and external monitors), lock keys, power and device HUDs, privacy dots |
| [features/media.md](features/media.md) | Now playing, controls, equaliser, synced lyrics |
| [features/clipboard-and-shelf.md](features/clipboard-and-shelf.md) | Clipboard history and search, paste from the island, file shelf with drag in and out |
| [features/launcher.md](features/launcher.md) | Search launcher: Alt+Space for apps, files, Settings pages and quick sums |
| [features/notes.md](features/notes.md) | Notes tab and reminders typed into the island |
| [features/notifications.md](features/notifications.md) | Mirrored notifications, Notifications tab, taskbar bell, our own toasts |
| [features/controls-and-capture.md](features/controls-and-capture.md) | Controls tab, screenshot, snip, copy text (OCR), screen recording |
| [features/call.md](features/call.md) | Call tab: camera mirror, microphone meter, mute, devices |
| [features/stats-and-fps.md](features/stats-and-fps.md) | CPU / GPU / memory / network, FPS counter and corner overlay |
| [features/widgets.md](features/widgets.md) | Today tab: clock, calendar, weather |
| [features/focus-timer.md](features/focus-timer.md) | Pomodoro focus timer: custom lengths, cycle, Focus view, task, history |
| [features/agents.md](features/agents.md) | Coding-agent activity: hook endpoint, events, Allow / Deny from the island, testing |
| [features/live-chat.md](features/live-chat.md) | Twitch and YouTube live chat: Chat tab and compact ticker |
| [features/taskbar.md](features/taskbar.md) | Glass taskbar on every display, flyouts, recent files, reorder, hiding the Windows taskbar safely |
| [features/wallpaper.md](features/wallpaper.md) | Video wallpaper, paused behind full-screen apps |
| [features/localisation.md](features/localisation.md) | Translations: Strings.resx, Hindi, Language setting, adding strings and languages |
| [features/packaging.md](features/packaging.md) | Sparse package (identity), releases and auto-update |

## Planned

| Page | What |
|---|---|
| [companion-app.md](companion-app.md) | Phone companion: possible features and what it needs (deferred) |

## Tools and libraries

| Page | What it covers |
|---|---|
| [tools/dotnet.md](tools/dotnet.md) | .NET 10 SDK, solution layout, central packages, build / test / format |
| [tools/cswin32.md](tools/cswin32.md) | Win32 interop via the CsWin32 source generator |
| [tools/vortice.md](tools/vortice.md) | Direct3D 12 / DXGI through Vortice: device, swap chain, frame pacing |
| [tools/skiasharp.md](tools/skiasharp.md) | SkiaSharp on the D3D12 backend, text shaping with HarfBuzz |
| [tools/windows-composition.md](tools/windows-composition.md) | Windows.UI.Composition in a Win32 window: backdrop blur, swap-chain surface |
| [tools/gsmtc.md](tools/gsmtc.md) | Global System Media Transport Controls |
| [tools/naudio.md](tools/naudio.md) | NAudio.Wasapi for volume, mute and device changes |
| [tools/wmi.md](tools/wmi.md) | WMI brightness events |
| [tools/winrt-apis.md](tools/winrt-apis.md) | Radios, network, power mode, clipboard, drag and drop, paste |
| [tools/managedshell.md](tools/managedshell.md) | ManagedShell for the glass taskbar |
| [tools/wpf.md](tools/wpf.md) | WPF on its own UI thread (taskbar, settings) |
| [tools/xunit.md](tools/xunit.md) | Unit tests for Core |
| [tools/github-actions.md](tools/github-actions.md) | CI workflow |
