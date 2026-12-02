using System.Text.Json;
using Islet.App.Settings;
using Islet.Core.Taskbar;

namespace Islet.App.Taskbar;

// Icon order and pin changes made on our bar. Kept apart from the Windows pins, which stay untouched,
// so switching back to the Windows taskbar shows exactly what it showed before. Used on the WPF thread only.
internal static class TaskbarLayoutStore
{
    private static readonly string FilePath = Path.Combine(SettingsStore.Folder, "taskbar.json");
    private static TaskbarLayout? s_current;

    public static event Action? Changed;

    public static TaskbarLayout Current => s_current ??= Load();

    public static void Save(TaskbarLayout layout)
    {
        s_current = layout;
        try
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(layout));
        }
        catch (IOException e)
        {
            CrashLog.Write("taskbar-layout", e.Message);
        }
        Changed?.Invoke();
    }

    private static TaskbarLayout Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<TaskbarLayout>(File.ReadAllText(FilePath)) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return new();
        }
    }
}
