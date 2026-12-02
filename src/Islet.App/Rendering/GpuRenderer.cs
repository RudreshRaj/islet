using SkiaSharp;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Islet.App.Rendering;

internal sealed class GpuRenderer : IDisposable
{
    private const int BufferCount = 2;
    private const Format BufferFormat = Format.B8G8R8A8_UNorm;
    private const SwapChainFlags ChainFlags = SwapChainFlags.FrameLatencyWaitableObject;

    private readonly IDXGIFactory4 _factory;
    private readonly IDXGIAdapter1 _adapter;
    private readonly ID3D12Device2 _device;
    private readonly ID3D12CommandQueue _queue;
    private readonly ID3D12Fence _fence;
    private readonly AutoResetEvent _fenceEvent = new(false);
    private readonly ID3D12CommandAllocator _allocator;
    private readonly GRVorticeD3DBackendContext _backend;
    private readonly GRContext _context;
    private readonly IDXGISwapChain3 _swapChain;
    private readonly ID3D12Resource[] _buffers = new ID3D12Resource[BufferCount];
    private readonly ID3D12GraphicsCommandList[] _toPresent = new ID3D12GraphicsCommandList[BufferCount];
    private ulong _fenceValue;

    public GpuRenderer(int width, int height)
    {
        _factory = DXGI.CreateDXGIFactory2<IDXGIFactory4>(false);
        (_adapter, _device) = CreateDevice(_factory);
        _queue = _device.CreateCommandQueue(new CommandQueueDescription(CommandListType.Direct));
        _fence = _device.CreateFence(0);
        _allocator = _device.CreateCommandAllocator(CommandListType.Direct);

        _backend = new GRVorticeD3DBackendContext { Adapter = _adapter, Device = _device, Queue = _queue };
        _context = GRContext.CreateDirect3D(_backend) ?? throw new InvalidOperationException("Skia could not create a Direct3D 12 context.");

        Width = width;
        Height = height;
        var description = new SwapChainDescription1(
            (uint)width, (uint)height, BufferFormat, false, Usage.RenderTargetOutput, BufferCount,
            Scaling.Stretch, SwapEffect.FlipSequential, AlphaMode.Premultiplied, ChainFlags);
        using (var chain = _factory.CreateSwapChainForComposition(_queue, description))
            _swapChain = chain.QueryInterface<IDXGISwapChain3>();
        _swapChain.MaximumFrameLatency = 1;
        FrameWaitHandle = _swapChain.FrameLatencyWaitableObject;
        CreateBuffers();
    }

    public int Width { get; private set; }
    public int Height { get; private set; }
    public nint FrameWaitHandle { get; }
    public nint SwapChainPointer => _swapChain.NativePointer;

    public void Render(Action<SKCanvas> draw)
    {
        var index = _swapChain.CurrentBackBufferIndex;
        using var info = new GRVorticeD3DTextureResourceInfo
        {
            Resource = _buffers[index],
            ResourceState = ResourceStates.Present,
            Format = BufferFormat,
            LevelCount = 1,
            SampleCount = 1,
        };
        using var target = new GRBackendRenderTarget(Width, Height, info);
        using (var surface = SKSurface.Create(_context, target, GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888))
        {
            draw(surface.Canvas);
            _context.Flush(surface);
        }
        _context.Submit(false);

        // Skia leaves the back buffer in RENDER_TARGET and SkiaSharp exposes no present-access flush, so we transition it.
        _queue.ExecuteCommandList(_toPresent[index]);
        _swapChain.Present(1, PresentFlags.None);
        _queue.Signal(_fence, ++_fenceValue);
    }

    public void Resize(int width, int height)
    {
        if (width == Width && height == Height)
            return;

        WaitForGpu();
        ReleaseBuffers();
        _swapChain.ResizeBuffers(BufferCount, (uint)width, (uint)height, BufferFormat, ChainFlags).CheckError();
        Width = width;
        Height = height;
        CreateBuffers();
    }

    public void Dispose()
    {
        WaitForGpu();
        ReleaseBuffers();
        _context.Dispose();
        _backend.Dispose();
        _swapChain.Dispose();
        _allocator.Dispose();
        _fence.Dispose();
        _fenceEvent.Dispose();
        _queue.Dispose();
        _device.Dispose();
        _adapter.Dispose();
        _factory.Dispose();
    }

    private static (IDXGIAdapter1, ID3D12Device2) CreateDevice(IDXGIFactory4 factory)
    {
        for (uint i = 0; factory.EnumAdapters1(i, out var adapter).Success; i++)
        {
            if ((adapter.Description1.Flags & AdapterFlags.Software) == 0 &&
                D3D12.D3D12CreateDevice(adapter, FeatureLevel.Level_11_0, out ID3D12Device2? device).Success &&
                device is not null)
            {
                return (adapter, device);
            }
            adapter.Dispose();
        }
        throw new NotSupportedException("No Direct3D 12 capable GPU was found.");
    }

    private void CreateBuffers()
    {
        for (uint i = 0; i < BufferCount; i++)
        {
            var buffer = _swapChain.GetBuffer<ID3D12Resource>(i);
            var list = _device.CreateCommandList<ID3D12GraphicsCommandList>(CommandListType.Direct, _allocator);
            list.ResourceBarrierTransition(buffer, ResourceStates.RenderTarget, ResourceStates.Present);
            list.Close();
            _buffers[i] = buffer;
            _toPresent[i] = list;
        }
    }

    private void ReleaseBuffers()
    {
        _context.Submit(true);
        for (var i = 0; i < BufferCount; i++)
        {
            _toPresent[i]?.Dispose();
            _buffers[i]?.Dispose();
        }
        _allocator.Reset();
    }

    private void WaitForGpu()
    {
        _queue.Signal(_fence, ++_fenceValue);
        if (_fence.CompletedValue >= _fenceValue)
            return;
        _fence.SetEventOnCompletion(_fenceValue, _fenceEvent.SafeWaitHandle.DangerousGetHandle());
        _fenceEvent.WaitOne();
    }
}
