# ManagedShell

Open-source (Apache-2.0) library from the Cairo Desktop project for writing Windows shell replacements in .NET. We use it for the glass taskbar only.

- Repo: https://github.com/cairoshell/ManagedShell
- Package: `ManagedShell` 0.0.374 (ships a `net10.0-windows` build)
- Reference app using it: RetroBar, https://github.com/dremin/RetroBar

## What we use

| Piece | Purpose |
|---|---|
| `ShellManager` | Owns the services below. Create it on a WPF thread that has an `Application`: its full-screen helper uses `Application.Current.Dispatcher` |
| `Tasks.GroupedWindows.SourceCollection` | Live `ObservableCollection<ApplicationWindow>` of windows (`ShowInTaskbar`, `State`, `Icon`, `BringToFront`, `Minimize`, `Close`) |
| `NotificationArea.TrayIcons` | Tray icons. ManagedShell registers its own `Shell_TrayWnd` so apps' `Shell_NotifyIcon` calls reach us; forward mouse input with `IconMouseDown/Up/Enter/Leave/Move` |
| `AppBarWindow` | WPF base window that registers an appbar (`SHAppBarMessage`) and handles auto-hide, full-screen apps and acrylic blur (`SetBlur`) |
| `ExplorerHelper.HideExplorerTaskbar` | Hides Explorer's taskbar (sets it to auto-hide and hides the window); setting it back to false restores it |
| `ShellHelper` | Start menu, search, action centre, notification centre, Task Manager, launching files |
| `ShellLinkHelper.GetLinkTarget` | Resolves pinned `.lnk` files to their executable |

## Project notes

- The hidden state outlives our process. Before hiding, `TaskbarGuard` writes `%LOCALAPPDATA%\Islet\taskbar-hidden` with the original appbar state. Whoever finds that file restores the taskbar:
  - a clean exit;
  - the unhandled-exception handler;
  - a watchdog process (`Islet.exe --taskbar-watchdog <pid>`);
  - the next start.
- After restoring, broadcast `TaskbarCreated` so apps re-add their tray icons to Explorer.
- Our own `Shell_TrayWnd` has the same class name as Explorer's. When looking for Explorer's, skip windows owned by our process.
- Pinned apps are read from `%APPDATA%\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar`.
- Which tray icons sit on the bar comes from `HKCU\Control Panel\NotifyIconSettings\*\IsPromoted`.

## Multiple displays

- With "Show on all displays" on, `TaskbarHost` keeps one `TaskbarWindow` per display. The main display's bar (screen `null`) carries the tray, quick settings and the bell; the others show Start, search, task view, their windows and the clock.
- Bars are matched to displays by device name (`Screen.DeviceName`), never by `HMONITOR`, because handles are reissued when a display is added or removed. `SystemEvents.DisplaySettingsChanged` adds and removes bars.
- A window belongs to the bar of the display `Screen.FromHandle` reports (for a minimised window, where it will restore). Moving a window to another display raises no task event, so each bar polls once a second.
- Each bar does its own auto-hide and appbar reservation for its display. Full-screen hiding comes from the island's rule, which watches the island's display, so it only hides the main bar.
- Explorer's `Shell_SecondaryTrayWnd` bars are hidden the same way as the main one (see `TaskbarGuard`).

## Jump lists

What could be read, tested on Windows 11 24H2:

| Part | Source | Status |
|---|---|---|
| Recent / frequent items | `IApplicationDocumentLists` (CLSID `86bec222-30f2-47e0-9f25-60d11cd75c28`): `SetAppID`, then `GetList(ADLT_RECENT)`, falling back to `ADLT_FREQUENT` | Works. Returns `IShellItem`s (files, folders, some web items) |
| The app's AppUserModelID | `PKEY_AppUserModel_ID` from `SHGetPropertyStoreFromParsingName` on the pinned `.lnk` or `SHGetPropertyStoreForWindow` on a window; the package ID for UWP windows | Chrome (`Chrome`), Explorer (`Microsoft.Windows.Explorer`), Office, VS Code, Electron and packaged apps report one |
| Apps with no explicit ID (classic Notepad, Command Prompt, many older Win32 apps) | The implicit ID is computed inside the shell and not exposed; guesses such as `{known-folder-GUID}\app.exe` return nothing | No recent items |
| Tasks and custom categories ("New incognito window") | `ICustomDestinationList` is write-only; the `CustomDestinations` files are undocumented | Not shown |

- Items open with their default handler (`ShellHelper.StartProcess`), not necessarily with the app whose list they came from.
- Pin / unpin never touches the Windows pins. Our pins and the Windows pins we hide are stored in `taskbar.json` (`TaskbarLayout` in Core), so turning the glass taskbar off shows the Windows taskbar exactly as before. Packaged apps are pinned as `shell:AppsFolder\<AUMID>`, others by executable path.

## Reordering

- Pressing an icon and moving it sideways past twice the system drag distance starts a drag. The icon list captures the mouse (so the button never sees its click) and the icon moves to the slot under the pointer.
- On release the shown keys are merged into the saved order (`TaskbarModel.MergeOrder`): keys not shown right now (closed apps, windows on another display) stay after the key they used to follow. `TaskbarModel.ApplyOrder` puts saved keys first, in order, and new entries back at their default position.
