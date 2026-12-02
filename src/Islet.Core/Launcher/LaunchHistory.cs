namespace Islet.Core.Launcher;

public sealed record LaunchUse(LaunchKind Kind, string Name, string Target, int Count, DateTimeOffset Last)
{
    public LaunchItem Item => new(Kind, Name, Target);
}

// What was opened from the launcher, how often and when: drives the recent list and ranks favourites higher.
public sealed class LaunchHistory
{
    public const int Capacity = 200;

    private readonly Dictionary<string, LaunchUse> _uses = [];

    public IEnumerable<LaunchUse> Uses => _uses.Values;

    public void Restore(IEnumerable<LaunchUse> uses)
    {
        _uses.Clear();
        foreach (var use in uses.OrderByDescending(u => u.Last).Take(Capacity))
            _uses[new LaunchItem(use.Kind, use.Name, use.Target).Key] = use;
    }

    public void Record(LaunchItem item, DateTimeOffset now)
    {
        if (item.Kind == LaunchKind.Calculation)
            return;
        var count = _uses.TryGetValue(item.Key, out var previous) ? previous.Count : 0;
        _uses[item.Key] = new LaunchUse(item.Kind, item.Name, item.Target, count + 1, now);
        if (_uses.Count > Capacity)
            _uses.Remove(_uses.MinBy(u => u.Value.Last).Key);
    }

    public void Forget(LaunchItem item) => _uses.Remove(item.Key);

    public IReadOnlyList<LaunchItem> Recent(int count) =>
        [.. _uses.Values.OrderByDescending(u => u.Last).Take(count).Select(u => u.Item)];

    // Up to about half the gap between match levels, so a favourite beats a slightly better match but never a prefix
    // match against a mere letters-in-order one.
    public int Boost(LaunchItem item, DateTimeOffset now)
    {
        if (!_uses.TryGetValue(item.Key, out var use))
            return 0;
        var age = now - use.Last;
        var recency = age < TimeSpan.FromDays(1) ? 100 : age < TimeSpan.FromDays(7) ? 50 : 0;
        return Math.Min(use.Count, 10) * 15 + recency;
    }
}
