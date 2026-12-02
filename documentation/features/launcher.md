# Search launcher

A Spotlight-style search bar: press the shortcut, type, press Enter to open an app, file, folder or Settings page.

## What the user sees

- **Alt+Space** (changeable in Settings > Keys) opens a glass search bar centred on the display under the cursor, a fifth of the way down. Pressing the shortcut again closes it.
- Before anything is typed it lists **Recent**: the last apps, files and Settings pages opened from it (up to 8).
- Typing shows up to 8 results, each with its icon, name, the folder it is in (files) and a kind label: App, Settings, Folder, File.
  - Apps and Settings pages come first, like top hits. Files fill the rest, with at least 3 places kept for them when they match.
  - Arithmetic such as `12*7+3` shows the result on top; Enter copies it.
- Keys: Up / Down to move, Enter to open, Ctrl+Enter to show a file or folder in Explorer, Esc to clear the text and then close.
- Clicking a result opens it. Clicking outside, or switching to another app, closes the bar.
- When the shortcut is taken by another app (PowerToys Run often holds Alt+Space), Ctrl+Alt+Space is used instead and Settings > Keys says so. A custom shortcut that is taken shows a warning there instead.

## How it works

- **Window.** `LauncherWindow` (WPF, on the shared WPF thread) with the same glass as the taskbar: a click-through `GlassWindow` underneath draws the blur, the WPF window is owned by it so it stays on top. It is created on first use and then hidden and shown. Unlike the island it takes focus, so it can be typed into; the shortcut arrives while another app is in front, so `BringToFront` joins that app's input queue (`AttachThreadInput`) before `SetForegroundWindow`.
- **Shortcut.** `HotkeyService` registers it on the island window (`IslandWindow.Launcher.cs`); `WM_HOTKEY` calls `LauncherHost.Toggle()`. `Hotkey` (Core) now accepts `Space` as a key.
- **Apps.** `AppCatalog` lists `shell:AppsFolder` (the Start menu's All apps: classic and Store apps) on its own STA thread through ManagedShell's `ShellFolder`. Listing takes about 3 s, so it runs when the settings apply and again when the bar opens if the list is older than 5 minutes; the bar uses the last list meanwhile. Apps open with `explorer.exe shell:AppsFolder\<parsing name>`, the same way the Start menu does. Icons come from ManagedShell `ShellItem`s, loaded in the background and cached per path.
- **Files and folders** come from two places, merged and de-duplicated by path:
  - **The Windows Search index.** `FileSearch` queries it through OLE DB (`Search.CollatorDSO`): `CONTAINS(System.FileName, '"term*"')` over every indexed file location (`SCOPE='file:'`), top 200 rows, 120 ms after the last key press. That answers in 100 to 300 ms; filtering out noise (`FileFilter`: dot folders, `node_modules`, `AppData`, `ProgramData`, `Start Menu`, `bin`, `obj`, `pkg`, package caches) and sorting by date modified happen in code, because doing them in SQL made queries take several seconds. By default Windows only indexes the user profile, so folders such as `C:\work` are missing from it.
  - **Our own folder index.** `FolderIndex` scans the search folders on a low-priority thread when the settings apply and every 15 minutes: file and folder names only, skipping hidden and system items, dot names, noise folders and junctions, at most 10 levels deep and 300,000 entries. `NameIndex` (Core) keeps name, parent folder and date modified per entry and answers in memory, keeping prefix, word-start, substring and all-words matches (no letters-in-order), best match first and then newest. By default the search folders are the top-level folders of each fixed drive that pass `SearchFolders.IsDefaultRoot` (Core): not Windows, Program Files, ProgramData, Users, `$` and dot folders, hidden or system folders, junctions, or toolchain roots such as `msys64`, `Ruby*`, `Python*`, `venv`, `nvm4w`. On the development PC that is `C:\work`, `C:\programming`, `C:	ools` and a few small ones: about 29,000 entries, scanned in about 1 s, a few MB of memory, and queries in under 20 ms.
  - If the search service is off, the folder index, apps and Settings still work.
- **Settings pages.** `SettingsPages` (Core) lists ten common `ms-settings:` pages by name.
- **Ranking.** `LaunchMatch` (Core) scores a name: exact > prefix > word start (also camelCase) > initials (`vsc` for Visual Studio Code) > substring > same text without spaces and punctuation (`wifi` for Wi-Fi) > all words present > letters in order. Letters-in-order matches are dropped when anything matches properly. `LaunchRanking` adds a boost from `LaunchHistory` (how often and how recently it was opened from the launcher) and splits apps and settings from files as above.
- **Calculator.** `Calculator` (Core) is a small parser for numbers, `+ - * x / % ^` and brackets. It never evaluates anything else.
- **History.** `%APPDATA%\Islet\launcher.json`, up to 200 entries. An entry that fails to open is forgotten.

## Key files

- `src/Islet.Core/Launcher/` (`LaunchItem`, `LaunchMatch`, `LaunchRanking`, `LaunchHistory`, `Calculator`, `FileFilter`, `SettingsPages`, `SearchFolders`, `NameIndex`)
- `src/Islet.App/Launcher/LauncherWindow.xaml`, `LauncherWindow.xaml.cs`, `LauncherHost.cs`
- `src/Islet.App/Services/Launcher/AppCatalog.cs`, `FileSearch.cs`, `FolderIndex.cs`
- `src/Islet.App/Window/IslandWindow.Launcher.cs`
- `tests/Islet.Core.Tests/LauncherTests.cs`

## Settings

- **General > Search launcher**: on or off (default on).
- **General > Search folders**: the folders the launcher indexes itself, with Add folder and Remove. Until the list is edited it shows the default folders (see above) and keeps following them; after an edit the saved list is used (`launcherFolders` in `settings.json`, absent until then).
- **Keys > Search launcher**: the shortcut (default `Alt+Space`). Empty turns the shortcut off.

## Testing by hand

1. Press Alt+Space over each display: the bar opens centred on the display under the cursor, with the text box focused.
2. Type `chrome`, `vsc`, `wifi`, a document name, and `12*7`. Check the order, icons and folder lines; Enter opens each; Ctrl+Enter on a file opens Explorer with it selected.
3. Reopen: what you opened is listed under Recent.
4. Esc with text clears it; Esc again closes. Click outside: closes.
5. With PowerToys Run on Alt+Space, the settings row says Ctrl+Alt+Space is used, and that shortcut works.
6. Type the name of a file under `C:\work` (or another search folder): it is listed with its folder. Settings > General > Search folders lists the default folders; Add folder and Remove change the list and the results within a few seconds.

## Known limits

- Files are searched by name only: in the Windows Search index and in the search folders. Anything else (another drive's deep folders, a folder removed from the list) is not found. Turning on Windows Settings > Privacy & security > Searching Windows > Enhanced makes Windows index the whole PC, and the launcher then finds those files through the index.
- The folder index is up to 15 minutes old: a file created a minute ago in `C:\work` shows up after the next scan (files in the Windows-indexed profile show up at once).
- Ctrl+Enter only applies to files and folders.
- Settings pages are matched by their name in the chosen language; in Hindi, English words such as "wifi" do not find them.
