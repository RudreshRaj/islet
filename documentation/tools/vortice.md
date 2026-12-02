# Vortice (Direct3D 12 / DXGI)

- Repo: https://github.com/amerkoleci/Vortice.Windows
- D3D12 programming guide: https://learn.microsoft.com/windows/win32/direct3d12/directx-12-programming-guide
- Composition swap chains: https://learn.microsoft.com/windows/win32/api/dxgi1_2/nf-dxgi1_2-idxgifactory2-createswapchainforcomposition
- Frame latency waitable object: https://learn.microsoft.com/windows/uwp/gaming/reduce-latency-with-dxgi-1-3-swap-chains

## How the renderer uses it (`Rendering/GpuRenderer.cs`)

1. `CreateDXGIFactory2<IDXGIFactory4>` and walk `EnumAdapters1`, skipping software adapters; the first adapter that creates an `ID3D12Device2` at feature level 11_0 wins.
2. One direct command queue, one fence, one command allocator.
3. `CreateSwapChainForComposition` (no HWND): 2 buffers, `B8G8R8A8_UNorm`, `FlipSequential`, `AlphaMode.Premultiplied`, flag `FrameLatencyWaitableObject`. Max frame latency is 1.
4. Each frame waits on `FrameLatencyWaitableObject` in the message loop (`MsgWaitForMultipleObjectsEx`), so rendering is paced by the compositor and costs nothing when idle.
5. After Skia submits, a pre-recorded command list transitions the back buffer `RENDER_TARGET -> PRESENT`, then `Present(1)`.

## Project notes

- SkiaSharp.Direct3D.Vortice 4.157 wants `ID3D12Device2`, not `ID3D12Device`.
- The swap chain is sized to the whole transparent canvas (460 x 150 DIP times the DPI scale), not the island. It is resized only on DPI or display change, after `WaitForGpu`.
- Debug layer is off. To enable while debugging, call `D3D12.D3D12GetDebugInterface` before device creation.
