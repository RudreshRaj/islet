using Islet.App.Services;
using Islet.App.Settings;
using Islet.Core.Audio;
using Islet.Core.Clipboard;
using Islet.Core.Island;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    private static readonly TimeSpan ShelfAfterDrop = TimeSpan.FromSeconds(2);
    private static readonly string ClipboardFile = Path.Combine(SettingsStore.Folder, "clipboard.json");
    private static readonly string ShelfFile = Path.Combine(SettingsStore.Folder, "shelf.json");

    private readonly ClipboardHistory _history = new();
    private readonly FileShelf _shelf = new();
    private ClipboardService? _clipboard;
    private ShelfDropTarget? _dropTarget;

    // The shelf tile whose Share / Remove buttons are showing, or -1.
    private int _shelfMenu = -1;

    private string _clipQuery = "";
    private (int Index, int X, int Y)? _press;
    private bool _dragged;

    private sealed record StoredClip(ClipKind Kind, string Text, string[]? Files, DateTimeOffset CopiedAt);

    private IReadOnlyList<int> ClipMatches => ClipboardSearch.Matches(_history.Items, _clipQuery);

    private int? ClipIndex(int match) => ClipMatches is var matches && (uint)match < (uint)matches.Count ? matches[match] : null;

    private bool ClipboardFromKeyboard => _island.IsPinned && _island.Panel == IslandPanel.Clipboard && _openedByKeyboard;

    // Typing goes to the island only while a text field is visibly waiting for it.
    private bool WantsText() => (_noteDraft is not null && _island.Panel == IslandPanel.Notes) || TypingTask || ClipboardFromKeyboard;

    private void OnChar(char c)
    {
        if (_noteDraft is not null)
            OnNoteChar(c);
        else if (TypingTask)
            OnTaskChar(c);
        else if (ClipboardFromKeyboard)
            SetClipQuery(_clipQuery + c);
    }

    private void SetClipQuery(string query) => Change(() =>
    {
        _clipQuery = query;
        _scroll = 0;
        _selected = ClipMatches.Count > 0 ? 0 : -1;
        _pinDeadline = null;
    });

    private void OnClipboardUpdate()
    {
        if (Demo)
            return;
        if (_ocrUntil is { } until && _clipboard?.Read(DateTimeOffset.Now) is { Kind: ClipKind.Image, Image: { } png })
        {
            _ocrUntil = null;
            if (Now <= until)
            {
                _ = CopyTextFromAsync(png);
                return;
            }
        }
        if (!_settings.ClipboardHistory || _clipboard?.Read(DateTimeOffset.Now) is not { } item)
            return;
        var ours = _clipboard.LastChangeWasOurs;
        Change(() => _history.Add(item));
        if (item.Pinned || _history.Items.FirstOrDefault()?.Pinned == true)
            SaveClipboard();
        if (!ours && _settings.Huds.Copied && _island.Mode != IslandMode.Expanded)
            ShowHud(HudState.Copied(item.Preview));
    }

    private void OpenClipboardPanel()
    {
        if (!_settings.ClipboardHistory)
            return;
        if (_island.IsPinned && _island.Panel == IslandPanel.Clipboard)
        {
            ClosePinned();
            return;
        }
        Change(() =>
        {
            _scroll = 0;
            _selected = _history.Items.Count > 0 ? 0 : -1;
            _openedByKeyboard = true;
            _pointerInside = false;
            _pinDeadline = Now + PinnedWithoutPointer;
            _island.Pin(IslandPanel.Clipboard, Now);
        });
    }

    // Keys only reach us through the low-level hook: while a note is being typed, or the clipboard was opened from the keyboard.
    private bool OnNavigationKey(HookedKey key)
    {
        if (_noteDraft is not null && _island.Panel == IslandPanel.Notes)
            return OnNoteKey(key);
        if (TypingTask)
            return OnTaskKey(key);
        if (!ClipboardFromKeyboard)
            return false;
        var matches = ClipMatches;
        switch (key)
        {
            case HookedKey.Escape when _clipQuery.Length > 0:
                SetClipQuery("");
                return true;
            case HookedKey.Escape:
                ClosePinned();
                return true;
            case HookedKey.Backspace:
                if (_clipQuery.Length > 0)
                    SetClipQuery(_clipQuery[..^1]);
                return true;
            case HookedKey.Enter when (uint)_selected < (uint)matches.Count:
                PasteItem(matches[_selected]);
                return true;
            case HookedKey.Up or HookedKey.Down when matches.Count > 0:
                Change(() =>
                {
                    _pinDeadline = null;
                    _selected = Math.Clamp(_selected + (key == HookedKey.Down ? 1 : -1), 0, matches.Count - 1);
                    var rows = Math.Max(1, IslandLayout.VisibleRows(CurrentRect));
                    if (_selected < _scroll)
                        _scroll = _selected;
                    else if (_selected >= _scroll + rows)
                        _scroll = _selected - rows + 1;
                });
                return true;
            default:
                return false;
        }
    }

    // Paste goes to the app that had focus before: the island never activates, so that app still does.
    private void PasteItem(int index)
    {
        if ((uint)index >= (uint)_history.Items.Count || _clipboard is null)
            return;
        var item = _history.Items[index];
        ClosePinned();
        if (!_clipboard.Write(item))
            return;
        _ = Task.Delay(60).ContinueWith(_ => PasteService.SendPaste(), TaskScheduler.Default);
    }

    // A press on a shelf tile becomes a drag once the pointer moves past the system drag threshold.
    private void OnPress(LPARAM lParam)
    {
        _dragged = false;
        _press = null;
        var (x, y) = ToDip(lParam);
        if (_island.Mode == IslandMode.Expanded && _island.Panel == IslandPanel.Shelf && PanelHitTest(x, y) is { Kind: HitKind.ShelfTile } hit)
            _press = (hit.Index, (short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
    }

    private bool EndPress()
    {
        _press = null;
        return _dragged;
    }

    private bool ShelfDragStarts(LPARAM lParam, WPARAM wParam)
    {
        if (_press is not { } press || (wParam.Value & 1) == 0)
            return false;
        var dx = Math.Abs((short)(lParam.Value & 0xFFFF) - press.X);
        var dy = Math.Abs((short)((lParam.Value >> 16) & 0xFFFF) - press.Y);
        if (dx <= PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXDRAG) && dy <= PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYDRAG))
            return false;
        _press = null;
        _dragged = true;
        if ((uint)press.Index < (uint)_shelf.Files.Count)
            ShelfDragSource.Drag([_shelf.Files[press.Index]]);
        return true;
    }

    private void SaveClipboard()
    {
        var pinned = _history.Items
            .Where(i => i.Pinned && i.Kind != ClipKind.Image)
            .Select(i => new StoredClip(i.Kind, i.Text, i.Files?.ToArray(), i.CopiedAt))
            .ToList();
        WriteJson(ClipboardFile, pinned);
    }

    private void SaveShelf() => WriteJson(ShelfFile, _shelf.Files);

    private void LoadClipboard()
    {
        if (ReadJson<List<StoredClip>>(ClipboardFile) is { } clips)
            _history.Restore(clips.Select(c => new ClipItem(c.Kind, c.Text, c.CopiedAt, Files: c.Files)));
        if (ReadJson<List<string>>(ShelfFile) is { } files)
            _shelf.Add(files.Where(f => File.Exists(f) || Directory.Exists(f)));
    }
}
