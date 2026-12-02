using Islet.Core.Launcher;

namespace Islet.App.Services;

// Our own name index of the search folders, for files the Windows Search index does not cover (by default it only
// indexes the user profile). Built on a low-priority thread and rebuilt every 15 minutes or when the folders change.
internal static class FolderIndex
{
    private const int MaxDepth = 10;
    private const int MaxEntries = 300_000;
    private static readonly TimeSpan RescanEvery = TimeSpan.FromMinutes(15);

    private static readonly Lock Sync = new();
    private static NameIndex s_index = NameIndex.Empty;
    private static IReadOnlyList<string> s_roots = [];
    private static Timer? s_timer;
    private static int s_scanning;

    public static NameIndex Current => Volatile.Read(ref s_index);

    // The folders searched when the user has not chosen any: the top-level folders of each fixed drive that pass the rule.
    public static IReadOnlyList<string> DefaultFolders()
    {
        var folders = new List<string>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                continue;
            try
            {
                folders.AddRange(new DirectoryInfo(drive.RootDirectory.FullName)
                    .EnumerateDirectories()
                    .Where(d => SearchFolders.IsDefaultRoot(d.Name, d.Attributes))
                    .Select(d => d.FullName));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
        return folders;
    }

    public static void Configure(IReadOnlyList<string> roots)
    {
        lock (Sync)
        {
            if (s_timer is not null && roots.SequenceEqual(s_roots, StringComparer.OrdinalIgnoreCase))
                return;
            s_roots = [.. roots];
            s_timer ??= new Timer(_ => Scan(), null, Timeout.Infinite, Timeout.Infinite);
            s_timer.Change(TimeSpan.Zero, RescanEvery);
        }
    }

    public static void Stop()
    {
        lock (Sync)
        {
            s_timer?.Dispose();
            s_timer = null;
            s_roots = [];
            Volatile.Write(ref s_index, NameIndex.Empty);
        }
    }

    private static void Scan()
    {
        if (Interlocked.Exchange(ref s_scanning, 1) == 1)
            return;
        var thread = Thread.CurrentThread;
        var priority = thread.Priority;
        try
        {
            thread.Priority = ThreadPriority.Lowest;
            IReadOnlyList<string> roots;
            lock (Sync)
                roots = s_roots;
            var index = Build(roots);
            lock (Sync)
            {
                if (ReferenceEquals(roots, s_roots))
                    Volatile.Write(ref s_index, index);
            }
        }
        finally
        {
            thread.Priority = priority;
            Volatile.Write(ref s_scanning, 0);
        }
    }

    private static NameIndex Build(IReadOnlyList<string> roots)
    {
        var index = new NameIndex();
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            RecurseSubdirectories = false,
        };
        var pending = new Stack<(string Path, int Depth)>();
        foreach (var root in roots)
        {
            if (Directory.Exists(root))
                pending.Push((root, 0));
        }
        while (pending.Count > 0 && index.Count < MaxEntries)
        {
            var (folder, depth) = pending.Pop();
            var parent = index.AddFolder(folder);
            try
            {
                foreach (var info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
                {
                    var isFolder = (info.Attributes & FileAttributes.Directory) != 0;
                    if (info.Name.StartsWith('.') || (isFolder && FileFilter.IsNoiseFolder(info.Name)))
                        continue;
                    index.Add(info.Name, parent, isFolder, info.LastWriteTimeUtc);
                    if (isFolder && depth < MaxDepth && (info.Attributes & FileAttributes.ReparsePoint) == 0)
                        pending.Push((info.FullName, depth + 1));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
        return index;
    }
}
