namespace Islet.Core.Launcher;

// File and folder names under the search folders, for the ones the Windows index does not cover. Entries keep the
// name, an index into a shared folder list and the last write time, so a few hundred thousand stay small.
public sealed class NameIndex
{
    private readonly List<string> _folders = [];
    private readonly List<Entry> _entries = [];

    private readonly record struct Entry(string Name, int Parent, bool IsFolder, long Modified);

    public static NameIndex Empty { get; } = new();

    public int Count => _entries.Count;

    public int AddFolder(string path)
    {
        _folders.Add(path);
        return _folders.Count - 1;
    }

    public void Add(string name, int parent, bool isFolder, DateTime modifiedUtc) =>
        _entries.Add(new Entry(name, parent, isFolder, modifiedUtc.Ticks));

    // Names that match properly (prefix, word start, substring, all words); letters-in-order matches would flood the list.
    // Best match first, then newest.
    public IReadOnlyList<LaunchItem> Find(string query, int max)
    {
        query = query.Trim();
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return [];
        var hits = new List<(Entry Entry, int Score)>();
        foreach (var entry in _entries)
        {
            if (!entry.Name.Contains(words[0], StringComparison.OrdinalIgnoreCase))
                continue;
            var score = LaunchMatch.Score(query, entry.Name);
            if (score >= LaunchMatch.Words)
                hits.Add((entry, score));
        }
        return
        [
            .. hits
                .OrderByDescending(h => h.Score)
                .ThenByDescending(h => h.Entry.Modified)
                .Take(max)
                .Select(h => new LaunchItem(h.Entry.IsFolder ? LaunchKind.Folder : LaunchKind.File, h.Entry.Name, Path.Combine(_folders[h.Entry.Parent], h.Entry.Name))),
        ];
    }
}
