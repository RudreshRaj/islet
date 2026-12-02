# Localisation

The island, taskbar, tray menu, settings window and Windows notifications are translatable. English and Hindi ship today.

## What the user sees

- **Settings > General > Language**: System default, English or हिन्दी. System default follows the Windows display language and falls back to English for languages without translations.
- The island switches at once. The taskbar and the settings window pick the new language up the next time they are created (restart the app, or reopen settings).
- Brand and technical names stay in English: Islet, Wi-Fi, Bluetooth, YouTube, Twitch, FPS, key names (Ctrl, Esc, Enter), file names and commands.

## How it works

- **One source of truth:** `src/Islet.App/Strings/Strings.resx` holds every user-visible string in English. Each translation is a sibling file named after its culture, such as `Strings.hi.resx`. The build puts each translation in a satellite assembly, and the single-file publish bundles it into the exe.
- **Typed access:** a `Strings` class (namespace `Islet.App`) is generated from `Strings.resx` at build time by the `GenerateStringsClass` target in `Islet.App.csproj`. C# code uses `Strings.Notes_Placeholder`. Strings with values use `{0}` placeholders and `Loc.F(Strings.Wifi_Connecting, name)`. XAML uses `{x:Static app:Strings.Settings_RunAtStartup}`.
  - The class is generated before XAML compilation, because the temporary assembly WPF builds for `x:Static` skips the normal resource step. The file lands in `obj/` and is not committed.
- **Core text:** Core has no resources. Where Core produces text (agent steps, tile labels, HUD labels, weather, "5m ago"), it calls `UiText.Get("Key", "English")` or `UiText.Format(...)`, from `src/Islet.Core/UiText.cs`. The app plugs its resource lookup in at startup; Core tests run without it and get the English text. These keys live in the same `Strings.resx`.
- **Switching:** `Loc.Apply(language)` (`src/Islet.App/Strings/Loc.cs`) runs at startup and on every settings change. It sets `Strings.Culture`, so every lookup on any thread uses the chosen language from the next frame on. It also sets the default UI culture for threads.
- **Fonts:** the island draws with Segoe UI and switches a string to a system font that covers its script (Nirmala UI for Devanagari) when Segoe UI lacks a glyph. WPF does its own font fallback.

## Add a string

1. Add a `<data name="Area_Name">` entry to `Strings.resx`. Area prefixes in use include Agents, Call, Chat, Clipboard, Common, Notes, Notifications, Settings, Taskbar, Tile, Timer and Wifi.
2. Add the same key to every translation (`Strings.hi.resx`). Keep the `{0}` placeholders.
3. Use it as `Strings.Area_Name`, or `Loc.F(...)` for placeholders. In Core, use `UiText.Get("Area_Name", "English text")` with exactly the English from `Strings.resx`.

`StringsTests` fails the build if a key is missing from a translation, a translation drops or adds a placeholder, or a Core `UiText` call's key or English text doesn't match `Strings.resx`.

## Add a language

1. Copy `Strings.hi.resx` to `Strings.<culture>.resx` (for example `Strings.ta.resx`) and translate every value.
2. Add an `EmbeddedResource` line for it in `Islet.App.csproj`, with `ManifestResourceName="Islet.App.Strings.<culture>"`, next to the Hindi one.
3. Add the culture to `Loc.Supported`, and to `Languages` plus a combo box item (the language's own name) in `SettingsWindow`.
4. Add the culture to `StringsTests.Languages`.
5. If the island draws its script with a font that is too wide, check the tight spots: Controls tiles, timer buttons, Call buttons and the Allow / Deny pills.

## Known limits

- Reminder times are parsed in English only ("in 10m", "at 5pm", "tomorrow").
- The island shortens text that doesn't fit by trimming characters, which can cut a Devanagari cluster before its vowel sign.
- Dates and times use the Windows regional format, not the chosen language.
- Text from other sources is shown as it comes: song titles, notification text, Wi-Fi names, agent messages and chat.
- Log files stay in English.

## Key files

- `src/Islet.App/Strings/Strings.resx`, `Strings.hi.resx`, `Loc.cs`
- `src/Islet.Core/UiText.cs`
- `src/Islet.App/Islet.App.csproj` (`GenerateStringsClass` target)
- `tests/Islet.Core.Tests/StringsTests.cs`
