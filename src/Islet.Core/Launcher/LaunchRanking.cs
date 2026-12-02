namespace Islet.Core.Launcher;

// Apps and Settings pages come first, like Spotlight's top hits, and files fill the rest with a few places kept for
// them. Letters-in-order matches only show when nothing matches properly.
public static class LaunchRanking
{
    public const int FileSlots = 3;

    public static IReadOnlyList<LaunchItem> Rank(string query, IEnumerable<LaunchItem> items, LaunchHistory history, DateTimeOffset now, int max)
    {
        var seen = new HashSet<string>();
        var scored = items
            .Where(i => seen.Add(i.Key))
            .Select(i => (Item: i, Match: LaunchMatch.Score(query, i.Name)))
            .Where(m => m.Match > 0)
            .ToList();
        if (scored.Any(m => m.Match >= LaunchMatch.Words))
            scored.RemoveAll(m => m.Match < LaunchMatch.Words);

        var ordered = scored
            .Select(m => (m.Item, Score: m.Match + history.Boost(m.Item, now)))
            .OrderByDescending(m => m.Score)
            .ThenBy(m => m.Item.Kind)
            .ThenBy(m => m.Item.Name.Length)
            .ThenBy(m => m.Item.Name, StringComparer.OrdinalIgnoreCase)
            .Select(m => m.Item)
            .ToList();
        var apps = ordered.Where(i => i.Kind is LaunchKind.App or LaunchKind.Setting).ToList();
        var files = ordered.Where(i => i.Kind is LaunchKind.File or LaunchKind.Folder).ToList();
        var appCount = Math.Min(apps.Count, max - Math.Min(files.Count, FileSlots));
        var fileCount = Math.Min(files.Count, max - appCount);
        return [.. apps.Take(appCount), .. files.Take(fileCount)];
    }
}
