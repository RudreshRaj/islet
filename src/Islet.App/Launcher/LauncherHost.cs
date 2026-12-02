using Islet.App.Settings;

namespace Islet.App.Launcher;

// Requested is the shortcut in the settings; Active is the one actually registered (null when another app holds it).
internal sealed record LauncherHotkeyStatus(string Requested, string? Active);

internal static class LauncherHost
{
    private static LauncherWindow? s_window;

    public static LauncherHotkeyStatus Status { get; private set; } = new("", null);

    public static event Action? StatusChanged;

    public static void SetStatus(LauncherHotkeyStatus status)
    {
        Status = status;
        StatusChanged?.Invoke();
    }

    public static void Toggle() => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        s_window ??= new LauncherWindow();
        s_window.Toggle();
    });

    public static void OpenWith(string query) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        s_window ??= new LauncherWindow();
        s_window.OpenWith(query);
    });

    public static void HideIfOpen() => WpfHost.Dispatcher.BeginInvoke(() => s_window?.HideLauncher());
}
