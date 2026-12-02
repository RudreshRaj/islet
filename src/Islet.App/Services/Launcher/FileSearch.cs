using System.Data.OleDb;
using System.Globalization;
using Islet.Core.Launcher;

namespace Islet.App.Services;

// Files and folders by name from two places: the Windows Search index (everything Windows indexes, by default the user
// profile) and our own FolderIndex of the search folders. A word-prefix CONTAINS query on the file name answers in about
// 100 ms; filtering noise and sorting by date happen here, because doing them in the query makes it take seconds.
internal static class FileSearch
{
    private const string Connection = "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';";
    private const int Fetch = 200;
    private const int Keep = 40;

    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static Task<IReadOnlyList<LaunchItem>> FindAsync(string query, CancellationToken cancel) =>
        Task.Run(() => Find(query, cancel), cancel);

    public static string ShortPath(string path) =>
        path.StartsWith(Profile, StringComparison.OrdinalIgnoreCase) ? "~" + path[Profile.Length..] : path;

    private static IReadOnlyList<LaunchItem> Find(string query, CancellationToken cancel)
    {
        if (FileFilter.SearchTerm(query) is not { } term)
            return [];
        var sql = string.Create(CultureInfo.InvariantCulture,
            $"SELECT TOP {Fetch} System.ItemPathDisplay, System.ItemNameDisplay, System.ItemType, System.DateModified FROM SystemIndex WHERE SCOPE='file:' AND CONTAINS(System.FileName, '\"{term}*\"')");
        var found = new List<(LaunchItem Item, DateTime Modified)>();
        ReadIndex(sql, found, cancel);
        var seen = new HashSet<string>(found.Select(f => f.Item.Target), StringComparer.OrdinalIgnoreCase);
        var own = FolderIndex.Current.Find(query, Keep).Where(i => seen.Add(i.Target));
        return [.. found.OrderByDescending(f => f.Modified).Take(Keep).Select(f => f.Item), .. own];
    }

    private static void ReadIndex(string sql, List<(LaunchItem Item, DateTime Modified)> found, CancellationToken cancel)
    {
        try
        {
            using var connection = new OleDbConnection(Connection);
            connection.Open();
            using var command = new OleDbCommand(sql, connection);
            using var reader = command.ExecuteReader();
            while (reader.Read() && !cancel.IsCancellationRequested)
            {
                if (reader.GetValue(0) is not string path || reader.GetValue(1) is not string name || FileFilter.IsNoise(path))
                    continue;
                var folder = reader.GetValue(2) is string type && type.Equals("Directory", StringComparison.OrdinalIgnoreCase);
                var modified = reader.GetValue(3) is DateTime date ? date : DateTime.MinValue;
                var parent = Path.GetDirectoryName(path) ?? "";
                found.Add((new LaunchItem(folder ? LaunchKind.Folder : LaunchKind.File, name, path, ShortPath(parent)), modified));
            }
        }
        catch (Exception e) when (e is OleDbException or InvalidOperationException)
        {
            // The Windows Search service is off or the index is rebuilding: our own folder index and apps still work.
        }
    }
}
