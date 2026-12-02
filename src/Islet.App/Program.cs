using Islet.App.Interop;
using Islet.App.Window;
using Windows.Win32;

namespace Islet.App;

internal static class Program
{
    [STAThread]
    private static unsafe void Main()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (args.FirstOrDefault() == Taskbar.TaskbarGuard.WatchdogArgument)
        {
            Taskbar.TaskbarGuard.RunWatchdog(args);
            return;
        }
        if (args.FirstOrDefault() == Services.UpdateService.ApplyArgument)
        {
            Services.UpdateService.RunApply(args);
            return;
        }

        CrashLog.Install();
        using var mutex = new Mutex(true, @"Local\Islet.SingleInstance", out var first);
        if (!first)
        {
            // Launching again (e.g. from the Start menu) while running opens settings in the running instance.
            var running = PInvoke.FindWindow(IslandWindow.ClassName, null);
            if (!running.IsNull)
                PInvoke.PostMessage(running, IslandWindow.OpenSettingsMessage, default, default);
            return;
        }

        // A previous run that was killed may have left the Windows taskbar hidden.
        Taskbar.TaskbarGuard.RestoreIfMarked();

        // Drag and drop needs OLE, not just COM, on the UI thread.
        PInvoke.OleInitialize(null);
        var dispatcher = CompositionInterop.CreateDispatcherQueueForCurrentThread();
        using var settings = new Settings.SettingsStore();
        Loc.Apply(settings.Current.Language);
        using var window = new IslandWindow(dispatcher.DispatcherQueue, settings);
        window.Run();
    }
}
