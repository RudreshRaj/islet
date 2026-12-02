using Islet.Core.Settings;

namespace Islet.App.Settings;

// settings.json in %APPDATA%\Islet. Edits from the settings window or a text editor are picked up live.
internal sealed class SettingsStore : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(200);

    private readonly Lock _gate = new();
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _reload;
    private string? _lastWritten;

    public SettingsStore()
    {
        Directory.CreateDirectory(Folder);
        Current = Read();
        if (!File.Exists(FilePath))
            Save(Current);

        _reload = new Timer(_ => Reload());
        _watcher = new FileSystemWatcher(Folder, Path.GetFileName(FilePath))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += (_, _) => _reload.Change(Debounce, Timeout.InfiniteTimeSpan);
        _watcher.Created += (_, _) => _reload.Change(Debounce, Timeout.InfiniteTimeSpan);
        _watcher.Renamed += (_, _) => _reload.Change(Debounce, Timeout.InfiniteTimeSpan);
    }

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Islet");

    public static string FilePath { get; } = Path.Combine(Folder, "settings.json");

    public AppSettings Current { get; private set; }

    public string? LastError { get; private set; }

    // Raised on a thread-pool thread.
    public event Action<AppSettings>? Changed;

    public void Save(AppSettings settings)
    {
        var json = SettingsSerializer.Serialize(settings);
        lock (_gate)
        {
            _lastWritten = json;
            Current = settings;
            LastError = null;
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, FilePath, overwrite: true);
        }
        Changed?.Invoke(settings);
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _reload.Dispose();
    }

    private void Reload()
    {
        AppSettings settings;
        lock (_gate)
        {
            var json = TryReadText();
            if (json is null || json == _lastWritten)
                return;
            _lastWritten = json;
            settings = SettingsSerializer.Deserialize(json, out var error);
            LastError = error;
            Current = settings;
        }
        Changed?.Invoke(settings);
    }

    private AppSettings Read()
    {
        var json = TryReadText();
        if (json is null)
            return new AppSettings();
        _lastWritten = json;
        var settings = SettingsSerializer.Deserialize(json, out var error);
        LastError = error;
        return settings;
    }

    // Editors save by truncate-then-write, so the file can be briefly locked or empty.
    private static string? TryReadText()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                return File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
        }
        return null;
    }
}
