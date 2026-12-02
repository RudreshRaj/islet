namespace Islet.Core.Taskbar;

public sealed record PinnedApp(string Name, string LinkPath, string? Target, string? AppUserModelId = null);

// The user's own changes on top of the Windows pins: icon order (entry keys), apps pinned here, and Windows pins hidden here.
public sealed record TaskbarLayout
{
    public IReadOnlyList<string> Order { get; init; } = [];
    public IReadOnlyList<PinnedApp> Pins { get; init; } = [];
    public IReadOnlyList<string> HiddenPins { get; init; } = [];
}

public sealed record OpenWindow(nint Handle, string AppKey, bool Active);

public sealed record TaskbarEntry(string Key, PinnedApp? Pin, IReadOnlyList<OpenWindow> Windows)
{
    public bool IsRunning => Windows.Count > 0;
    public bool IsActive => Windows.Any(w => w.Active);
}

public enum TaskClickKind
{
    Launch,
    Activate,
    Minimize,
}

public readonly record struct TaskClick(TaskClickKind Kind, nint Handle = 0);

public static class TaskbarModel
{
    // Windows of one app share a button; packaged apps are told apart by AppUserModelID, the rest by executable.
    public static string AppKey(string? exePath, string? appUserModelId = null) =>
        !string.IsNullOrEmpty(appUserModelId) ? "aumid:" + appUserModelId.ToLowerInvariant()
        : !string.IsNullOrEmpty(exePath) ? Path.GetFullPath(exePath).ToLowerInvariant()
        : "";

    // Windows keeps pin order in the binary Taskband "Favorites" value, one shell item per pin. Its layout is
    // undocumented, but each pin's name appears in it (UTF-16 at either byte alignment, or ASCII), in order.
    public static IReadOnlyList<string> OrderPins(IEnumerable<string> names, byte[]? favorites)
    {
        var list = names.ToList();
        if (favorites is not { Length: > 1 })
            return [.. list.Order(StringComparer.OrdinalIgnoreCase)];
        var even = System.Text.Encoding.Unicode.GetString(favorites);
        var odd = System.Text.Encoding.Unicode.GetString(favorites, 1, favorites.Length - 1);
        var ascii = System.Text.Encoding.Latin1.GetString(favorites);
        long Offset(string name)
        {
            long[] found =
            [
                ascii.IndexOf(name, StringComparison.OrdinalIgnoreCase),
                even.IndexOf(name, StringComparison.OrdinalIgnoreCase) is var e and >= 0 ? e * 2L : -1,
                odd.IndexOf(name, StringComparison.OrdinalIgnoreCase) is var o and >= 0 ? o * 2L + 1 : -1,
            ];
            return found.Where(f => f >= 0).DefaultIfEmpty(long.MaxValue).Min();
        }
        return [.. list.OrderBy(Offset).ThenBy(n => n, StringComparer.OrdinalIgnoreCase)];
    }

    public static IReadOnlyList<TaskbarEntry> Build(IEnumerable<PinnedApp> pins, IEnumerable<OpenWindow> windows)
    {
        var groups = new Dictionary<string, List<OpenWindow>>();
        var order = new List<string>();
        foreach (var window in windows)
        {
            if (window.AppKey.Length == 0)
                continue;
            if (!groups.TryGetValue(window.AppKey, out var list))
            {
                groups[window.AppKey] = list = [];
                order.Add(window.AppKey);
            }
            list.Add(window);
        }

        var entries = new List<TaskbarEntry>();
        var used = new HashSet<string>();
        foreach (var pin in pins)
        {
            var key = PinKey(pin);
            if (!used.Add(key))
                continue;
            entries.Add(new TaskbarEntry(key, pin, groups.TryGetValue(key, out var open) ? open : []));
        }
        foreach (var key in order)
        {
            if (used.Add(key))
                entries.Add(new TaskbarEntry(key, null, groups[key]));
        }
        return entries;
    }

    // Like the Windows taskbar: launch when nothing is open, minimise a lone active window,
    // and otherwise step through the app's windows starting after the active one.
    public static TaskClick Click(TaskbarEntry entry)
    {
        if (entry.Windows.Count == 0)
            return new TaskClick(TaskClickKind.Launch);
        var active = entry.Windows.ToList().FindIndex(w => w.Active);
        if (active < 0)
            return new TaskClick(TaskClickKind.Activate, entry.Windows[0].Handle);
        if (entry.Windows.Count == 1)
            return new TaskClick(TaskClickKind.Minimize, entry.Windows[0].Handle);
        return new TaskClick(TaskClickKind.Activate, entry.Windows[(active + 1) % entry.Windows.Count].Handle);
    }

    public static string PinKey(PinnedApp pin) =>
        pin.AppUserModelId is { Length: > 0 } id ? AppKey(null, id)
        : pin.Target is { Length: > 0 } target ? AppKey(target)
        : "pin:" + pin.LinkPath.ToLowerInvariant();

    public static IEnumerable<PinnedApp> ApplyPins(IEnumerable<PinnedApp> windowsPins, TaskbarLayout layout)
    {
        var hidden = new HashSet<string>(layout.HiddenPins, StringComparer.OrdinalIgnoreCase);
        return windowsPins.Where(p => !hidden.Contains(p.LinkPath)).Concat(layout.Pins);
    }

    // Entries the user has placed keep that order; any other entry goes back to its default position.
    public static IReadOnlyList<TaskbarEntry> ApplyOrder(IReadOnlyList<TaskbarEntry> entries, IReadOnlyList<string> order)
    {
        if (order.Count == 0)
            return entries;
        var rank = new Dictionary<string, int>();
        for (var i = 0; i < order.Count; i++)
            rank.TryAdd(order[i], i);
        var result = entries.Where(e => rank.ContainsKey(e.Key)).OrderBy(e => rank[e.Key]).ToList();
        for (var i = 0; i < entries.Count; i++)
        {
            if (!rank.ContainsKey(entries[i].Key))
                result.Insert(Math.Min(i, result.Count), entries[i]);
        }
        return result;
    }

    // After a drag: the shown keys in their new order, with remembered keys that are not shown right now
    // slotted back in after the key they used to follow.
    public static IReadOnlyList<string> MergeOrder(IReadOnlyList<string> saved, IReadOnlyList<string> shown, int limit = 200)
    {
        var result = shown.Distinct().ToList();
        var present = new HashSet<string>(result);
        for (var i = 0; i < saved.Count; i++)
        {
            if (present.Contains(saved[i]))
                continue;
            var at = 0;
            for (var j = i - 1; j >= 0; j--)
            {
                var before = result.IndexOf(saved[j]);
                if (before >= 0)
                {
                    at = before + 1;
                    break;
                }
            }
            result.Insert(at, saved[i]);
            present.Add(saved[i]);
        }
        return result.Count > limit ? result[..limit] : result;
    }
}
