# CsWin32

- Repo and docs: https://github.com/microsoft/CsWin32
- API lookup (names to put in NativeMethods.txt): https://learn.microsoft.com/windows/win32/api/

## Usage

Add an API, constant or enum name on its own line in `src/Islet.App/NativeMethods.txt`, then build. Generated code appears under `Windows.Win32.PInvoke` (functions, constants) and namespaces such as `Windows.Win32.UI.WindowsAndMessaging` (structs, enums).

```powershell
dotnet build src/Islet.App    # regenerates
```

## Project notes

- Some APIs differ per architecture (e.g. `Shell_NotifyIcon` / `NOTIFYICONDATAW`); CsWin32 refuses them under AnyCPU (`PInvoke005`). The App builds `x64` for this reason. Adding ARM64 later means a `win-arm64` build, not AnyCPU.
- Constants that belong to an enum must be listed by enum name (`PInvoke004`). Example: `OBJECT_IDENTIFIER`, not `OBJID_WINDOW`.
- Marshalling is on (the default). `WNDCLASSEXW.lpfnWndProc` is a `WNDPROC` delegate; keep it in a static field so the GC never collects it while the window class lives. The same applies to the `WINEVENTPROC` in `OcclusionService`.
- Enum types used only as casts (e.g. `VIRTUAL_KEY` with `GetKeyState(int)`) must be listed by name, or they are not generated.
- The low-level keyboard hook (`WH_KEYBOARD_LL`) callback runs on the UI thread through the message loop. Returning 1 swallows the key, which is how volume keys bypass the Windows flyout. The matching key-up is swallowed too.
- COM interfaces are generated as classic `[ComImport]` interfaces with pointer parameters (e.g. `IDropTarget.DragEnter(IDataObject, MODIFIERKEYS_FLAGS, POINTL, DROPEFFECT*)`). A plain class implementing one works as a drop target with `RegisterDragDrop`, after `OleInitialize`. Inspect signatures with `dotnet build -p:EmitCompilerGeneratedFiles=true` (output under `obj/.../generated/`).
- Some enums are generated `internal` to another scope and aren't accessible (`DVASPECT`); use the documented literal with a comment.
- `AppendMenu`'s friendly overload wants a `SafeHandle`; we pass the raw `HMENU` with a `fixed` string pointer instead.
- COM interop for composition (`ICompositorDesktopInterop`, `ICompositorInterop`) is not generated; it's hand-written vtable calls in `Interop/CompositionInterop.cs`.
