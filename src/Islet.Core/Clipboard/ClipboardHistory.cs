namespace Islet.Core.Clipboard;

// Pinned items first (in pin order), then the most recent copies.
public sealed class ClipboardHistory
{
    public const int MaxItems = 50;
    public const int MaxImages = 8;

    private readonly List<ClipItem> _items = [];

    public IReadOnlyList<ClipItem> Items => _items;

    public void Add(ClipItem item)
    {
        var existing = _items.FindIndex(i => i.Key == item.Key);
        if (existing >= 0)
        {
            var old = _items[existing];
            _items.RemoveAt(existing);
            item = item with { Pinned = old.Pinned };
        }

        _items.Insert(item.Pinned ? 0 : FirstUnpinned(), item);
        Trim();
    }

    public void TogglePin(int index)
    {
        if ((uint)index >= (uint)_items.Count)
            return;
        var item = _items[index];
        _items.RemoveAt(index);
        var updated = item with { Pinned = !item.Pinned };
        _items.Insert(FirstUnpinned(), updated);
    }

    public void Remove(int index)
    {
        if ((uint)index < (uint)_items.Count)
            _items.RemoveAt(index);
    }

    public void ClearUnpinned() => _items.RemoveAll(i => !i.Pinned);

    public void Restore(IEnumerable<ClipItem> pinned)
    {
        foreach (var item in pinned)
        {
            if (_items.All(i => i.Key != item.Key))
                _items.Insert(FirstUnpinned(), item with { Pinned = true });
        }
    }

    private int FirstUnpinned()
    {
        var index = _items.FindIndex(i => !i.Pinned);
        return index < 0 ? _items.Count : index;
    }

    private void Trim()
    {
        var images = 0;
        for (var i = 0; i < _items.Count; i++)
        {
            if (_items[i] is { Kind: ClipKind.Image, Pinned: false } && ++images > MaxImages)
                _items.RemoveAt(i--);
        }
        while (_items.Count > MaxItems && _items.FindLastIndex(i => !i.Pinned) is var last and >= 0)
            _items.RemoveAt(last);
    }
}
