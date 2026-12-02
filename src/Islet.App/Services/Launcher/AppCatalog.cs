using System.Diagnostics;
using Islet.Core.Launcher;
using ManagedShell.ShellFolders;

namespace Islet.App.Services;

// Every app in the Start menu's All apps list (classic and Store apps), read from shell:AppsFolder. Listing takes a
// few seconds, so it runs on its own thread and the launcher works with the last list until the new one arrives.
internal static class AppCatalog
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

    private static IReadOnlyList<LaunchItem> s_apps = [];
    private static long s_loadedAt = long.MinValue;
    private static int s_loading;

    public static IReadOnlyList<LaunchItem> Apps => Volatile.Read(ref s_apps);

    public static event Action? Changed;

    public static void Refresh()
    {
        var loadedAt = Interlocked.Read(ref s_loadedAt);
        if (loadedAt != long.MinValue && Environment.TickCount64 - loadedAt < MaxAge.TotalMilliseconds)
            return;
        if (Interlocked.Exchange(ref s_loading, 1) == 1)
            return;
        var thread = new Thread(Load) { IsBackground = true, Name = "AppCatalog" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public static string ShellPath(string target) => @"shell:AppsFolder\" + target;

    public static void Open(string target) =>
        Process.Start(new ProcessStartInfo("explorer.exe", ShellPath(target)) { UseShellExecute = true });

    private static void Load()
    {
        try
        {
            using var folder = new ShellFolder("shell:AppsFolder", IntPtr.Zero, false, false);
            var apps = folder.Files
                .Where(f => !string.IsNullOrWhiteSpace(f.DisplayName) && !string.IsNullOrWhiteSpace(f.Path))
                .Select(f => new LaunchItem(LaunchKind.App, f.DisplayName, f.Path))
                .ToList();
            Volatile.Write(ref s_apps, apps);
            Interlocked.Exchange(ref s_loadedAt, Environment.TickCount64);
            Changed?.Invoke();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            CrashLog.Write("apps-catalog", e.Message);
        }
        finally
        {
            Volatile.Write(ref s_loading, 0);
        }
    }
}
