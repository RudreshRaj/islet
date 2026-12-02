using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Ole;
using Windows.Win32.System.SystemServices;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;

namespace Islet.App.Services;

// Drags shelf files out to Explorer or any app. The shell builds the data object, so targets get the same
// formats as a drag from Explorer (file list, shell IDs, file names).
[ComVisible(true)]
internal sealed unsafe class ShelfDragSource : IDropSource
{
    private static readonly HRESULT Drop = (HRESULT)0x00040100;
    private static readonly HRESULT Cancel = (HRESULT)0x00040101;
    private static readonly HRESULT DefaultCursors = (HRESULT)0x00040102;

    public static void Drag(IReadOnlyList<string> files)
    {
        var ids = files.Select(f => (nint)PInvoke.ILCreateFromPath(f)).Where(id => id != 0).ToArray();
        if (ids.Length == 0)
            return;
        try
        {
            fixed (nint* list = ids)
            {
                PInvoke.SHCreateShellItemArrayFromIDLists((uint)ids.Length, (ITEMIDLIST**)list, out var items).ThrowOnFailure();
                var handler = PInvoke.BHID_DataObject;
                var iid = typeof(System.Runtime.InteropServices.ComTypes.IDataObject).GUID;
                items.BindToHandler(null, &handler, &iid, out var raw);
                var data = (System.Runtime.InteropServices.ComTypes.IDataObject)Marshal.GetObjectForIUnknown((nint)raw);
                Marshal.Release((nint)raw);
                PInvoke.DoDragDrop(data, new ShelfDragSource(), DROPEFFECT.DROPEFFECT_COPY | DROPEFFECT.DROPEFFECT_LINK, out _);
            }
        }
        catch (COMException e)
        {
            CrashLog.Write("shelf-drag", e.Message);
        }
        finally
        {
            foreach (var id in ids)
                PInvoke.ILFree((ITEMIDLIST*)id);
        }
    }

    public HRESULT QueryContinueDrag(BOOL fEscapePressed, MODIFIERKEYS_FLAGS grfKeyState) =>
        fEscapePressed ? Cancel
        : (grfKeyState & MODIFIERKEYS_FLAGS.MK_LBUTTON) == 0 ? Drop
        : (HRESULT)0;

    public HRESULT GiveFeedback(DROPEFFECT dwEffect) => DefaultCursors;
}
