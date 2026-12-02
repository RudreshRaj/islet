namespace Islet.Core.Notifications;

public sealed record NotificationItem(uint Id, string AppId, string App, string Title, string Body, DateTimeOffset Time);

// One row in the island: an app's newest notification plus how many more it has waiting.
public sealed record NotificationGroup(string AppId, string App, NotificationItem Latest, IReadOnlyList<uint> Ids)
{
    public int Count => Ids.Count;
    public int More => Count - 1;
}

public static class NotificationFeed
{
    public static IReadOnlyList<NotificationGroup> Group(IEnumerable<NotificationItem> items) =>
        [.. items
            .GroupBy(i => i.AppId)
            .Select(g =>
            {
                var ordered = g.OrderByDescending(i => i.Time).ToList();
                return new NotificationGroup(g.Key, ordered[0].App, ordered[0], [.. ordered.Select(i => i.Id)]);
            })
            .OrderByDescending(g => g.Latest.Time)];

    public static string Ago(TimeSpan span) => span.TotalMinutes < 1 ? UiText.Get("Ago_Now", "now")
        : span.TotalHours < 1 ? UiText.Format("Ago_Minutes", "{0}m", (int)span.TotalMinutes)
        : span.TotalDays < 1 ? UiText.Format("Ago_Hours", "{0}h", (int)span.TotalHours)
        : UiText.Format("Ago_Days", "{0}d", (int)span.TotalDays);
}
