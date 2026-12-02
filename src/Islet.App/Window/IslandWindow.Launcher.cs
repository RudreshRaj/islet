using Islet.App.Launcher;
using Islet.App.Services;
using Islet.Core.Settings;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    // PowerToys Run and similar tools often hold Alt+Space; with the default shortcut taken, Ctrl+Alt+Space is used instead.
    private const string LauncherFallbackHotkey = "Ctrl+Alt+Space";

    private void ApplyLauncherSettings(AppSettings settings)
    {
        var requested = settings.Launcher ? settings.LauncherHotkey : "";
        if (requested.Length == 0)
        {
            _hotkeys.Register(HotkeyService.LauncherId, "");
            LauncherHost.HideIfOpen();
            LauncherHost.SetStatus(new LauncherHotkeyStatus("", null));
            FolderIndex.Stop();
            return;
        }

        string? active = null;
        if (_hotkeys.Register(HotkeyService.LauncherId, requested))
            active = requested;
        else if (IsDefault(requested) && _hotkeys.Register(HotkeyService.LauncherId, LauncherFallbackHotkey))
            active = LauncherFallbackHotkey;
        LauncherHost.SetStatus(new LauncherHotkeyStatus(requested, active));
        AppCatalog.Refresh();
        FolderIndex.Configure(settings.LauncherFolders ?? FolderIndex.DefaultFolders());
        // Developer switch for checking the launcher visually without the shortcut: ISLET_OPEN_LAUNCHER=<query>.
        if (Environment.GetEnvironmentVariable("ISLET_OPEN_LAUNCHER") is { } query && !_launcherOpenedForDev)
        {
            _launcherOpenedForDev = true;
            LauncherHost.OpenWith(query);
        }
    }

    private bool _launcherOpenedForDev;

    private static bool IsDefault(string hotkey) =>
        Hotkey.TryParse(hotkey, out var parsed) && Hotkey.TryParse(new AppSettings().LauncherHotkey, out var standard) && parsed == standard;
}
