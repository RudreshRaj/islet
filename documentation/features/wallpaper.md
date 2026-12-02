# Video wallpaper

A muted, looping video behind the desktop icons.

## What the user sees

Choose a video (MP4, WMV or MOV) in Settings and it plays as the desktop background, under the icons. "Turn off" brings the normal wallpaper back.

## How it works

- `WallpaperHost` (WPF thread) creates a borderless WPF window with a `MediaElement` (muted, stretched to fill, restarted on end).
- Sending message `0x052C` to `Progman` makes Explorer split the wallpaper into its own `WorkerW` window. Then:
  - **Windows 11 24H2 and later:** that WorkerW stays inside Progman. Our window becomes a child of Progman, placed under the icon view (`SHELLDLL_DefView`) and above the WorkerW.
  - **Earlier versions:** WorkerW is a top-level window after the one that hosts the icons, and our window becomes its child.
- `SetPaused` pauses the video (without closing it) while the island reports a full-screen app or game in front (`IslandVisibility.FullScreen`), and resumes it when that app leaves.
- On stop it reapplies the saved desktop wallpaper so Explorer repaints.

## Key files

- `src/Islet.App/Wallpaper/WallpaperHost.cs`
- `src/Islet.App/Window/IslandWindow.cs` (`ApplySettings` → `_wallpaper.Apply`, `OnVisibility` → `_wallpaper.SetPaused`)

## Settings

Wallpaper > Video (Choose video… / Turn off). Stored as `WallpaperVideo` in settings.json.

## Testing by hand

Pick a short MP4, then show the desktop (Win+D): the video plays under the icons. Start a full-screen game or an F11 video: the wallpaper pauses and resumes afterwards. Turn it off and the normal wallpaper returns.

## Known limits

- One video stretched over the primary desktop area.
- Not tested across Explorer restarts; changing the setting re-attaches it.
