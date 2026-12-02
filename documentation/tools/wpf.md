# WPF (settings window)

- Docs: https://learn.microsoft.com/dotnet/desktop/wpf/
- Fluent theme (`ThemeMode`): https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net90#fluent-theme

## How it is used

- `Settings/SettingsWindow.xaml(.cs)` is the only WPF UI. The island itself is never WPF; it stays raw Win32 + composition + Skia.
- `Settings/SettingsUi.cs` runs WPF on its **own STA thread** with `Dispatcher.Run()`. The island's thread runs a custom `MsgWaitForMultipleObjectsEx` loop that WPF's keyboard handling doesn't know about. Created on first open, reused afterwards.
- `ThemeMode = ThemeMode.System` gives the Windows 11 Fluent look, following light/dark mode. It is still marked experimental (`WPF0001`), suppressed around that one line.
- Every change saves (300 ms debounce) to `settings.json` through `SettingsStore`. The island picks it up from the store's `Changed` event, so there is no Save button.
- Opening: left-click the tray icon, tray menu > Settings…, or launch Islet again while it's running (the second instance posts `WM_APP+2` to the island window and exits).

## Project notes

- `<UseWPF>true</UseWPF>` drops `System.IO` from implicit usings (clash with `System.Windows.Shapes.Path`), so the csproj adds `<Using Include="System.IO" />`.
- XAML classes are `public` by default; `x:ClassModifier="internal"` keeps the window internal, matching the rest of the app.
- Bindable row types (`RuleRow`) must be public for WPF data binding.
- Inside `Islet.App`, `Window` resolves to our `Islet.App.Window` namespace, so code-behind spells out `System.Windows.Window`.
