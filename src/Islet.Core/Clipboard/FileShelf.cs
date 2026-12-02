namespace Islet.Core.Clipboard;

// Files parked on the island for later. Holds paths only; nothing is copied or moved.
public sealed class FileShelf
{
    public const int MaxFiles = 30;

    private readonly List<string> _files = [];

    public IReadOnlyList<string> Files => _files;

    public int Add(IEnumerable<string> paths)
    {
        var added = 0;
        foreach (var path in paths)
        {
            if (_files.Contains(path, StringComparer.OrdinalIgnoreCase) || _files.Count >= MaxFiles)
                continue;
            _files.Add(path);
            added++;
        }
        return added;
    }

    public void Remove(int index)
    {
        if ((uint)index < (uint)_files.Count)
            _files.RemoveAt(index);
    }

    public void Clear() => _files.Clear();
}
