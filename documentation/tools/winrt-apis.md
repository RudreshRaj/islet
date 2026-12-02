# WinRT and system APIs used directly

No package needed: these come with the `net10.0-windows10.0.19041.0` target (CsWinRT projection) or are plain DLL exports.

| Area | API | Docs |
|---|---|---|
| Wi-Fi / Bluetooth on/off | `Windows.Devices.Radios.Radio` (`RequestAccessAsync`, `GetRadiosAsync`, `SetStateAsync`, `StateChanged`) | https://learn.microsoft.com/uwp/api/windows.devices.radios.radio |
| Network name | `Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()` | https://learn.microsoft.com/uwp/api/windows.networking.connectivity.networkinformation |
| Power mode slider | `powrprof!PowerGetEffectiveOverlayScheme` / `PowerSetActiveOverlayScheme` | Exported but undocumented; GUIDs below |
| Sleep | `powrprof!SetSuspendState` | https://learn.microsoft.com/windows/win32/api/powrprof/nf-powrprof-setsuspendstate |
| Lock | `user32!LockWorkStation` | https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-lockworkstation |
| Clipboard | `AddClipboardFormatListener`, `OpenClipboard`, `GetClipboardData`, `SetClipboardData` | https://learn.microsoft.com/windows/win32/dataxchg/clipboard |
| Drag and drop | `OleInitialize`, `RegisterDragDrop` + our `IDropTarget` | https://learn.microsoft.com/windows/win32/api/ole2/nf-ole2-registerdragdrop |
| Paste into the previous app | `SendInput` (Ctrl+V) | https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-sendinput |

## Project notes

- Power-mode overlay GUIDs: Efficiency `961cc777-2547-4f9d-8174-7d86181b8a7a`, Balanced `00000000-0000-0000-0000-000000000000`, Performance `ded574b5-45a0-4f42-8737-46345c09c238`. The slider (and so these calls) exists only while the **Balanced** power plan is active; otherwise the tile shows "Unavailable".
- Private clipboard content: skip anything carrying the `ExcludeClipboardContentFromMonitorProcessing` or `Clipboard Viewer Ignore` formats, or `CanIncludeInClipboardHistory` = 0. Password managers set these.
- Images are read as `PNG` when offered, else `CF_DIB`. A DIB is a BMP without its 14-byte file header, so we prepend one and let Skia decode it. When writing an image we offer both PNG and a bottom-up 32-bit DIB.
