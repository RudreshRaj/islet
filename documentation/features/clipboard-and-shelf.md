# Clipboard history and shelf

## What the user sees

**Clipboard history**
- Every copy shows a short "Copied" HUD and is added to the Clipboard tab.
- Ctrl+Alt+V opens the tab from the keyboard. Arrow keys and Enter paste the selected item into the app you were typing in, and Esc closes the tab.
- **Search:** while the tab is open from the keyboard, just type. The list filters as you type (every word has to match the text, a file path or the kind, such as "image" or "link"); the bottom line shows the query and the match count. Backspace edits, Esc clears the search and a second Esc closes the tab. Enter, arrows and clicks act on the filtered list.
- Click a row to paste it, click the star to pin it, and right-click to remove it.
- Items are labelled by kind: text, link, colour, path, code, image or files.

**Shelf**
- Drag files onto the island: the Shelf tab opens and the files park there.
- Click a file to open it, or drag it out into Explorer or any app (it behaves like a drag from Explorer). "Copy all" puts every file on the clipboard, "Clear" empties the shelf, and right-click a file for **Share** (the Windows share sheet: Nearby Sharing, Mail, other apps) or **Remove**.

## How it works

- `ClipboardService` listens with `AddClipboardFormatListener`. It reads text, files and images (DIB to PNG) on the island thread, and skips content that password managers mark private (`ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory`, `Clipboard Viewer Ignore`). Our own writes are flagged, so pasting from history doesn't show a "Copied" HUD.
- `ClipboardHistory` (Core) keeps up to 50 items, at most 8 of them images, and pinned items never drop off. `ClipItem` classifies the content and builds the preview.
- Pasting: the island never takes focus, so `PasteService` writes the item to the clipboard and sends Ctrl+V with `SendInput`. It lands in the app that still has focus.
- Keys while the tab is open from the keyboard arrive through the low-level keyboard hook (`KeyboardHookService`), because the island cannot receive keyboard focus.
- Typed characters come from the same hook: `KeyboardHookService` turns key presses into text with `ToUnicodeEx`, only while a text field wants input, and skips keys held with Ctrl, Alt or Win. Those keys are kept from the app that has focus. `ClipboardSearch` (Core) does the filtering.
- `ShelfDropTarget` is an OLE drop target on the island window. `ShelfDragSource` starts the drag out once the pointer moves past the system drag distance; the shell builds the data object, so targets get the same formats as a drag from Explorer. `FileShelf` (Core) keeps up to 30 paths.
- Share uses `IDataTransferManagerInterop` through `DataTransferManagerInterop` (`ShareService`): the sheet opens for the island window, and the file or folder is handed over as a `StorageFile` / `StorageFolder` when the sheet asks for it.
- Pinned clips (not images) and shelf files are saved to `%APPDATA%\Islet\clipboard.json` and `shelf.json`.

## Key files

- `src/Islet.Core/Clipboard/ClipItem.cs`, `ClipboardHistory.cs`, `ClipboardSearch.cs`, `FileShelf.cs`
- `src/Islet.App/Services/Clipboard/ClipboardService.cs`, `PasteService.cs`, `ShelfDropTarget.cs`, `ShelfDragSource.cs`, `ShareService.cs`
- `src/Islet.App/Window/IslandWindow.Clipboard.cs`
- `src/Islet.App/Scene/IslandScene.Panels.cs`

## Settings

- **Clipboard and shelf:** Clipboard history on or off.
- **Keys:** the clipboard shortcut (default Ctrl+Alt+V).
- **Alerts and notifications:** the Copied HUD.

## Testing by hand

1. Copy text, a URL, `#ff8800`, a file in Explorer and a screenshot. Each one shows a HUD and gets the right label.
2. In Notepad press Ctrl+Alt+V, pick an item with the arrows and press Enter.
3. Press Ctrl+Alt+V and type part of an earlier copy: the list narrows. Backspace, then Esc twice.
4. Drag two files onto the pill, click one to open it, then drag the other into an Explorer folder.
5. Right-click a shelf file > Share: the Windows share sheet opens with that file. Right-click > Remove takes it off the shelf; clicking anywhere else closes the two buttons.

## Known limits

- Search works only when the tab was opened from the keyboard; hovering the island does not capture keys.
- Images are not kept across restarts.

The "Copied" HUD reacts to any clipboard change. If text is copied as soon as you select it, the app you're in is doing that, not Islet: some terminals and editors copy on select.
