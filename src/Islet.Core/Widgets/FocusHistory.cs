namespace Islet.Core.Widgets;

public sealed record FocusEntry(DateTimeOffset Finished, int Minutes, string Task);

// Finished focus sessions, kept for a few weeks: today's minutes and sessions, and the last seven days for a chart.
public sealed class FocusHistory
{
    private const int KeepDays = 60;
    private readonly List<FocusEntry> _entries = [];

    public IReadOnlyList<FocusEntry> Entries => _entries;

    public void Add(FocusEntry entry)
    {
        _entries.Add(entry);
        var cutoff = entry.Finished.AddDays(-KeepDays);
        _entries.RemoveAll(e => e.Finished < cutoff);
    }

    public void Restore(IEnumerable<FocusEntry> entries)
    {
        _entries.Clear();
        _entries.AddRange(entries.OrderBy(e => e.Finished));
    }

    public (int Minutes, int Sessions) Day(DateOnly day)
    {
        var minutes = 0;
        var sessions = 0;
        foreach (var e in _entries)
        {
            if (DateOnly.FromDateTime(e.Finished.LocalDateTime) != day)
                continue;
            minutes += e.Minutes;
            sessions++;
        }
        return (minutes, sessions);
    }

    // Minutes per day for the last seven days, oldest first, ending with today.
    public int[] Week(DateOnly today)
    {
        var week = new int[7];
        for (var i = 0; i < 7; i++)
            week[i] = Day(today.AddDays(i - 6)).Minutes;
        return week;
    }

    public static string FormatMinutes(int minutes) =>
        minutes < 60 ? $"{minutes}m" : minutes % 60 == 0 ? $"{minutes / 60}h" : $"{minutes / 60}h {minutes % 60}m";
}
