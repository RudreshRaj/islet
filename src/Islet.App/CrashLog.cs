namespace Islet.App;

internal static class CrashLog
{
    public static string Directory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Islet", "logs");

    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Write("unhandled", e.ExceptionObject);
            Taskbar.TaskbarGuard.RestoreIfMarked();
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write("unobserved-task", e.Exception);
            e.SetObserved();
        };
    }

    public static void Write(string kind, object error)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var file = Path.Combine(Directory, $"{DateTime.Now:yyyy-MM-dd}.log");
            File.AppendAllText(file, $"[{DateTime.Now:O}] {kind}: {error}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Logging must never take the app down with it.
        }
    }
}
