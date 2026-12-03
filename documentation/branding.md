# Branding

Everything visual about Islet lives in [`assets/brand`](../assets/brand). The sources are SVG and HTML, and the PNGs and the app icon are rendered from them.

## Files

| File | Use |
|---|---|
| `islet-mark.svg` | The app mark (source of truth): a dark pill floating over a soft horizon on a navy-to-violet tile |
| `islet-mark.png` | 512 px render of the mark |
| `islet-logo-dark.png` / `islet-logo-light.png` | Mark and wordmark, for dark and light backgrounds (the README picks one by theme) |
| `islet-banner.png` | 1280 × 640: GitHub social preview and README header |
| `islet-linkedin.png` | 1200 × 627: link preview size for LinkedIn and other social posts |
| `source/logo.html`, `source/banner.html`, `source/outro.html` | Layout sources for the logo, banners and the video's title and closing cards |
| `src/Islet.App/Assets/app.ico` | App, tray and package icon (16–256 px), packed from the mark |

Screenshots are in [`assets/screenshots`](../assets/screenshots) and videos in [`assets/video`](../assets/video). `islet-tour.mp4` is the 1080p tour: a title card, a glide into the island as it opens, every panel zoomed in, the HUDs, a glide down onto the glass taskbar, and a closing card with the repository link. `islet-tour-music.mp4` is the same cut with a quiet original ambient soundtrack, synthesised for this project and free to use. `islet-tour.gif` is the zoomed panel part, for the README. They're captured from the demo mode (see [architecture.md](architecture.md#developer-switches)), so they never show personal data.

## Regenerating

```powershell
scripts\make-brand.ps1
```

It needs Chrome or Edge, which it runs headless. Re-run `scripts\register-package.ps1` afterwards, so the package logos pick up the new icon.

## Palette

| Token | Hex | Where |
|---|---|---|
| Night | `#12142c` | Backgrounds |
| Deep violet | `#2a1d4f` | Tile and banner gradients |
| Island | `#04040a` | The pill |
| Lavender | `#a78bfa` | Accent gradient start |
| Sky | `#7dd3fc` | Horizon line |
| Mint | `#5eead4` | Accent gradient end, live dot |
| Mist | `#f5f3ff` | Text on dark |

Type is Segoe UI Variable Display, semibold for the wordmark with tight tracking.
