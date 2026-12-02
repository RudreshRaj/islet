using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Ole;
using Windows.Win32.System.SystemServices;
using Windows.Win32.UI.Shell;

namespace Islet.App.Services;

// OLE drop target on the island window: dragging files over the pill opens the shelf, dropping parks them there.
[ComVisible(true)]
internal sealed unsafe class ShelfDropTarget(Action onEnter, Action onLeave, Action<List<string>> onDrop) : IDropTarget
{
    private const ushort CfHDrop = 15;

    private bool _hasFiles;

    public void DragEnter(IDataObject pDataObj, MODIFIERKEYS_FLAGS grfKeyState, POINTL pt, DROPEFFECT* pdwEffect)
    {
        var format = FilesFormat();
        _hasFiles = pDataObj.QueryGetData(&format) == (HRESULT)0;
        *pdwEffect = _hasFiles ? DROPEFFECT.DROPEFFECT_COPY : DROPEFFECT.DROPEFFECT_NONE;
        if (_hasFiles)
            onEnter();
    }

    public void DragOver(MODIFIERKEYS_FLAGS grfKeyState, POINTL pt, DROPEFFECT* pdwEffect) =>
        *pdwEffect = _hasFiles ? DROPEFFECT.DROPEFFECT_COPY : DROPEFFECT.DROPEFFECT_NONE;

    public void DragLeave()
    {
        if (_hasFiles)
            onLeave();
        _hasFiles = false;
    }

    public void Drop(IDataObject pDataObj, MODIFIERKEYS_FLAGS grfKeyState, POINTL pt, DROPEFFECT* pdwEffect)
    {
        *pdwEffect = DROPEFFECT.DROPEFFECT_NONE;
        if (!_hasFiles)
            return;
        _hasFiles = false;

        var format = FilesFormat();
        pDataObj.GetData(&format, out var medium);
        try
        {
            var files = ClipboardService.QueryFiles((HDROP)medium.u.hGlobal.Value);
            *pdwEffect = DROPEFFECT.DROPEFFECT_COPY;
            onDrop(files);
        }
        finally
        {
            PInvoke.ReleaseStgMedium(ref medium);
        }
    }

    private static FORMATETC FilesFormat() => new()
    {
        cfFormat = CfHDrop,
        dwAspect = 1, // DVASPECT_CONTENT
        lindex = -1,
        tymed = (uint)TYMED.TYMED_HGLOBAL,
    };
}
