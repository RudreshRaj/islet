namespace Islet.Core.Launcher;

// Ties sort in this order: apps first, then settings pages, folders and files.
public enum LaunchKind
{
    Calculation,
    App,
    Setting,
    Folder,
    File,
}

// Target is what opens it: an AppsFolder parsing name, an ms-settings URI, a file system path or the calculated value.
public sealed record LaunchItem(LaunchKind Kind, string Name, string Target, string? Detail = null)
{
    public string Key => $"{Kind}:{Target}";
}
