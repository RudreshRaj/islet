using System.Runtime.InteropServices;

namespace Islet.App.Taskbar;

internal sealed record JumpItem(string Name, string Target, string? FilePath);

// Recent and frequent items come from the documented IApplicationDocumentLists, keyed by the app's
// AppUserModelID. Apps without an explicit ID (classic Notepad, many older Win32 apps) have none to read,
// and the tasks section (ICustomDestinationList) is write-only, so it is not shown.
internal static class JumpLists
{
    private const int RecentList = 0;
    private const int FrequentList = 1;
    private const uint NormalDisplay = 0;
    private const uint FileSystemPath = 0x80058000;
    private const uint ParsingPath = 0x80028000;
    private static readonly Guid DocumentListsClass = new("86bec222-30f2-47e0-9f25-60d11cd75c28");
    private static readonly Guid UnknownId = new("00000000-0000-0000-C000-000000000046");
    private static PropertyKey s_appUserModelId = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);

    public static IReadOnlyList<JumpItem> Recent(string appUserModelId, int max = 8)
    {
        var items = Read(appUserModelId, RecentList, max);
        return items.Count > 0 ? items : Read(appUserModelId, FrequentList, max);
    }

    private static List<JumpItem> Read(string appUserModelId, int list, int max)
    {
        var result = new List<JumpItem>();
        try
        {
            if (Type.GetTypeFromCLSID(DocumentListsClass) is not { } type || Activator.CreateInstance(type) is not IApplicationDocumentLists docs)
                return result;
            docs.SetAppID(appUserModelId);
            var iid = typeof(IObjectArray).GUID;
            if (docs.GetList(list, (uint)max, ref iid, out var found) != 0 || found is not IObjectArray array)
                return result;
            var count = array.GetCount();
            for (uint i = 0; i < count && result.Count < max; i++)
            {
                var unknown = UnknownId;
                if (array.GetAt(i, ref unknown, out var item) == 0 && item is IShellItem shell && ToJumpItem(shell) is { } jump
                    && !result.Any(r => r.Target.Equals(jump.Target, StringComparison.OrdinalIgnoreCase)))
                    result.Add(jump);
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            CrashLog.Write("jumplist", e.Message);
        }
        return result;
    }

    private static JumpItem? ToJumpItem(IShellItem item)
    {
        var name = DisplayName(item, NormalDisplay);
        var path = DisplayName(item, FileSystemPath);
        var target = path ?? DisplayName(item, ParsingPath);
        return string.IsNullOrEmpty(name) || string.IsNullOrEmpty(target) ? null : new JumpItem(name, target, path);
    }

    private static string? DisplayName(IShellItem item, uint kind)
    {
        if (item.GetDisplayName(kind, out var pointer) != 0 || pointer == IntPtr.Zero)
            return null;
        try
        {
            return Marshal.PtrToStringUni(pointer);
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    // Packaged apps and apps that set an explicit ID (Chrome, Edge, VS Code, Office, Explorer) report one on
    // their windows and on their pinned shortcuts.
    public static string? ForWindow(nint hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        return SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) == 0 ? ReadId(store) : null;
    }

    public static string? ForShortcut(string path)
    {
        var iid = typeof(IPropertyStore).GUID;
        return SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0, ref iid, out var store) == 0 ? ReadId(store) : null;
    }

    private static string? ReadId(IPropertyStore store)
    {
        var value = default(PropVariant);
        try
        {
            if (store.GetValue(ref s_appUserModelId, out value) != 0 || value.Type != 31 || value.Pointer == IntPtr.Zero)
                return null;
            return Marshal.PtrToStringUni(value.Pointer) is { Length: > 0 } id ? id : null;
        }
        finally
        {
            PropVariantClear(ref value);
            Marshal.ReleaseComObject(store);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(Guid format, uint id)
    {
        public Guid Format = format;
        public uint Id = id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public IntPtr Pointer;
        public IntPtr Extra;
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(nint hwnd, ref Guid riid, out IPropertyStore store);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bindContext, int flags, ref Guid riid, out IPropertyStore store);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [ComImport, Guid("3c594f9f-9f30-47a1-979a-c9e83d3d0a06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationDocumentLists
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string id);

        [PreserveSig]
        int GetList(int type, uint count, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object list);
    }

    [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        uint GetCount();

        [PreserveSig]
        int GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid riid, out IntPtr result);

        void GetParent(out IShellItem parent);

        [PreserveSig]
        int GetDisplayName(uint kind, out IntPtr name);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        uint GetCount();

        void GetAt(uint index, out PropertyKey key);

        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropVariant value);
    }
}
