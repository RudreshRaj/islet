using System.Runtime.InteropServices;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace Islet.App.Interop;

internal static unsafe partial class CompositionInterop
{
    private static readonly Guid IidCompositorDesktopInterop = new("29E691FA-4567-4DCA-B319-D0F207EB6807");
    private static readonly Guid IidCompositorInterop = new("25297D5C-3AD4-4C9C-B5CF-E36A38512330");

    private const int DqTypeThreadCurrent = 2;
    private const int DqApartmentSta = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int Size;
        public int ThreadType;
        public int ApartmentType;
    }

    [LibraryImport("CoreMessaging.dll")]
    private static partial int CreateDispatcherQueueController(DispatcherQueueOptions options, out nint controller);

    // The created objects live for the whole process, so the extra reference taken by FromAbi is never released.
    public static DispatcherQueueController CreateDispatcherQueueForCurrentThread()
    {
        var options = new DispatcherQueueOptions
        {
            Size = sizeof(DispatcherQueueOptions),
            ThreadType = DqTypeThreadCurrent,
            ApartmentType = DqApartmentSta,
        };
        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out var ptr));
        return DispatcherQueueController.FromAbi(ptr);
    }

    public static DesktopWindowTarget CreateDesktopWindowTarget(Compositor compositor, nint hwnd, bool topmost)
    {
        var interop = QueryInterface(compositor, IidCompositorDesktopInterop);
        try
        {
            var create = (delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)(*(void***)interop)[3];
            nint result;
            Marshal.ThrowExceptionForHR(create(interop, hwnd, topmost ? 1 : 0, &result));
            return DesktopWindowTarget.FromAbi(result);
        }
        finally
        {
            Marshal.Release(interop);
        }
    }

    public static ICompositionSurface CreateSurfaceForSwapChain(Compositor compositor, nint swapChain)
    {
        var interop = QueryInterface(compositor, IidCompositorInterop);
        try
        {
            var create = (delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)(*(void***)interop)[4];
            nint result;
            Marshal.ThrowExceptionForHR(create(interop, swapChain, &result));
            return MarshalInterface<ICompositionSurface>.FromAbi(result);
        }
        finally
        {
            Marshal.Release(interop);
        }
    }

    private static nint QueryInterface(object winrtObject, Guid iid)
    {
        var unknown = ((IWinRTObject)winrtObject).NativeObject.ThisPtr;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in iid, out var ptr));
        return ptr;
    }
}
