# SkiaSharp

- Docs: https://learn.microsoft.com/dotnet/api/skiasharp
- Repo: https://github.com/mono/SkiaSharp
- Gallery / fiddle: https://mono.github.io/SkiaSharp/gallery/

## How it is wired

- `GRContext.CreateDirect3D(new GRVorticeD3DBackendContext { Adapter, Device, Queue })` shares the renderer's D3D12 device and queue.
- Each frame wraps the current back buffer: `GRVorticeD3DTextureResourceInfo` (state `Present`, format `B8G8R8A8_UNorm`, 1 level, 1 sample) -> `GRBackendRenderTarget` -> `SKSurface.Create(..., GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888)`.
- `Scene/IslandScene.cs` draws in DIPs; the canvas is scaled by `dpi / 96`.
- Text uses `SKShaper` (SkiaSharp.HarfBuzz) plus `SKFontManager.MatchCharacter` fallback, so titles in Devanagari, CJK and other scripts render with a system font that has the glyphs.

## Project notes

- **A shader is multiplied by the paint's alpha.** Reusing one `SKPaint` for faded content and then for a gradient made the glass tint nearly invisible after a panel faded out. Set the paint colour to opaque white before assigning a shader.

- SkiaSharp 4.x deprecates `SKPath.MoveTo/LineTo` (use `SKPathBuilder`, then `Detach()`) and `SKTypeface.ContainsGlyph` (use `SKFont.ContainsGlyph`). Under warnings-as-errors the old calls break the build.
- SkiaSharp exposes no "flush for present" access mode, so Skia leaves the back buffer in `RENDER_TARGET`. The renderer adds its own transition to `PRESENT` (see vortice.md). Wrapping a fresh `SKSurface` each frame keeps Skia's state tracking in step with that.
- Native D3D support is in `SkiaSharp.NativeAssets.Win32` (the export is `gr_direct_context_make_direct3d`).
