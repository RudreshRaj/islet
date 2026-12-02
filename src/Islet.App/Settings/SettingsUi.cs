using System.Windows.Threading;

namespace Islet.App.Settings;

internal static class SettingsUi
{
    private static SettingsWindow? s_window;

    public static void Show(SettingsStore store) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        if (s_window is null)
        {
            s_window = new SettingsWindow(store);
            s_window.Closed += (_, _) => s_window = null;
            s_window.Show();
        }
        if (s_window.WindowState == System.Windows.WindowState.Minimized)
            s_window.WindowState = System.Windows.WindowState.Normal;
        s_window.Activate();
    });
}

// WPF gets its own STA thread so its input handling never depends on the island's custom message loop.
// An Application object exists because ManagedShell's taskbar code reaches for Application.Current.
internal static class WpfHost
{
    private static readonly Lazy<Dispatcher> s_dispatcher = new(Start);

    public static Dispatcher Dispatcher => s_dispatcher.Value;

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            dispatcher = app.Dispatcher;
            // A failure in one WPF window (launcher, taskbar, settings) is logged instead of taking the island down with it.
            app.DispatcherUnhandledException += (_, e) =>
            {
                CrashLog.Write("wpf", e.Exception);
                e.Handled = true;
            };
            ready.Set();
            app.Run();
        })
        { IsBackground = true, Name = "Wpf" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }
}
