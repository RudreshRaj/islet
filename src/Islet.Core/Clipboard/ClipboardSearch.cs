namespace Islet.Core.Clipboard;

public static class ClipboardSearch
{
    // Every space-separated word has to appear somewhere in the item: its text, file paths or kind ("image", "link").
    public static IReadOnlyList<int> Matches(IReadOnlyList<ClipItem> items, string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = new List<int>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            if (words.All(w => Contains(items[i], w)))
                matches.Add(i);
        }
        return matches;
    }

    private static bool Contains(ClipItem item, string word) =>
        item.Text.Contains(word, StringComparison.OrdinalIgnoreCase)
        || item.Kind.ToString().Contains(word, StringComparison.OrdinalIgnoreCase)
        || item.Files?.Any(f => f.Contains(word, StringComparison.OrdinalIgnoreCase)) == true;
}
