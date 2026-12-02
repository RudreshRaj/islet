# Windows.UI.Composition in a Win32 window

- Overview: https://learn.microsoft.com/windows/apps/desktop/modernize/using-the-visual-layer-with-win32
- `ICompositorDesktopInterop`: https://learn.microsoft.com/windows/win32/api/windows.ui.composition.interop/nn-windows-ui-composition-interop-icompositordesktopinterop
- `ICompositorInterop`: https://learn.microsoft.com/windows/win32/api/windows.ui.composition.interop/nn-windows-ui-composition-interop-icompositorinterop
- `HostBackdropBrush`: https://learn.microsoft.com/uwp/api/windows.ui.composition.compositor.createhostbackdropbrush

## Visual tree (`Window/IslandWindow.cs`)

```
DesktopWindowTarget (topmost) on the island HWND
└─ ContainerVisual root
   ├─ SpriteVisual backdrop   HostBackdropBrush, clipped by CompositionGeometricClip(RoundedRectangleGeometry)
   └─ SpriteVisual content    CompositionSurfaceBrush over the D3D12 swap chain (Skia draws tint, text, icons)
```

The backdrop offset, size and corner radius are updated every animation frame to follow the spring-animated island.

## Project notes

- Needs a `DispatcherQueue` on the UI thread before creating the `Compositor`: `CreateDispatcherQueueController` from CoreMessaging.dll, on the current thread, COM STA (`Program.Main` is `[STAThread]`). The Win32 message loop pumps it.
- The window uses `WS_EX_NOREDIRECTIONBITMAP` (no GDI surface; all content comes from composition) plus `TOOLWINDOW | TOPMOST | NOACTIVATE`.
- Click-through outside the island uses `SetWindowRgn` with a rounded region matching the current island shape.
- **Windows 11 opt-in:** the window must call `DwmSetWindowAttribute(DWMWA_USE_HOSTBACKDROPBRUSH, TRUE)`. Without it `HostBackdropBrush` renders solid black. Found by testing over a striped window.
- The blur is the system's host backdrop. It needs "Transparency effects" turned on in Settings > Personalization > Colors. With it off, the island shows only the Skia tint.
- CsWinRT objects are turned into COM pointers with `((IWinRTObject)obj).NativeObject.ThisPtr` plus `QueryInterface`. Results come back through `DesktopWindowTarget.FromAbi` and `MarshalInterface<ICompositionSurface>.FromAbi`.
