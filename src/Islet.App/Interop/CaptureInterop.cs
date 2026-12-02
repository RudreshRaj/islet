using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Islet.App.Interop;

// Bridges between Direct3D 11 COM objects and the WinRT types Windows.Graphics.Capture and Windows.Media use.
internal static unsafe partial class CaptureInterop
{
    private static readonly Guid IidGraphicsCaptureItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid IidGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid IidDxgiInterfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11SurfaceFromDXGISurface(nint dxgiSurface, out nint graphicsSurface);

    public static GraphicsCaptureItem CreateItemForMonitor(nint monitor)
    {
        var factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(factory.ThisPtr, in IidGraphicsCaptureItemInterop, out var interop));
        try
        {
            var create = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(void***)interop)[4];
            var iid = IidGraphicsCaptureItem;
            nint item;
            Marshal.ThrowExceptionForHR(create(interop, monitor, &iid, &item));
            try
            {
                return GraphicsCaptureItem.FromAbi(item);
            }
            finally
            {
                Marshal.Release(item);
            }
        }
        finally
        {
            Marshal.Release(interop);
        }
    }

    public static IDirect3DDevice CreateDevice(nint dxgiDevice)
    {
        Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, out var device));
        try
        {
            return MarshalInterface<IDirect3DDevice>.FromAbi(device);
        }
        finally
        {
            Marshal.Release(device);
        }
    }

    public static IDirect3DSurface CreateSurface(nint dxgiSurface)
    {
        Marshal.ThrowExceptionForHR(CreateDirect3D11SurfaceFromDXGISurface(dxgiSurface, out var surface));
        try
        {
            return MarshalInterface<IDirect3DSurface>.FromAbi(surface);
        }
        finally
        {
            Marshal.Release(surface);
        }
    }

    // Returns an owned reference to the surface's underlying COM interface (for example ID3D11Texture2D).
    public static nint GetInterface(IDirect3DSurface surface, Guid iid)
    {
        var unknown = MarshalInspectable<IDirect3DSurface>.FromManaged(surface);
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in IidDxgiInterfaceAccess, out var access));
            try
            {
                var get = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(void***)access)[3];
                nint result;
                Marshal.ThrowExceptionForHR(get(access, &iid, &result));
                return result;
            }
            finally
            {
                Marshal.Release(access);
            }
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }
}
