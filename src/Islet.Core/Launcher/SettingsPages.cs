namespace Islet.Core.Launcher;

// A handful of Windows Settings pages people open often, searchable by name.
public static class SettingsPages
{
    public static IReadOnlyList<LaunchItem> All =>
    [
        Page(UiText.Get("Launcher_SettingsWifi", "Wi-Fi settings"), "ms-settings:network-wifi"),
        Page(UiText.Get("Launcher_SettingsBluetooth", "Bluetooth settings"), "ms-settings:bluetooth"),
        Page(UiText.Get("Launcher_SettingsDisplay", "Display settings"), "ms-settings:display"),
        Page(UiText.Get("Launcher_SettingsSound", "Sound settings"), "ms-settings:sound"),
        Page(UiText.Get("Launcher_SettingsBattery", "Battery and power settings"), "ms-settings:powersleep"),
        Page(UiText.Get("Launcher_SettingsApps", "Installed apps"), "ms-settings:appsfeatures"),
        Page(UiText.Get("Launcher_SettingsUpdate", "Windows Update"), "ms-settings:windowsupdate"),
        Page(UiText.Get("Launcher_SettingsWallpaper", "Background and wallpaper"), "ms-settings:personalization-background"),
        Page(UiText.Get("Launcher_SettingsNotifications", "Notification settings"), "ms-settings:notifications"),
        Page(UiText.Get("Launcher_SettingsStorage", "Storage settings"), "ms-settings:storagesense"),
    ];

    private static LaunchItem Page(string name, string uri) => new(LaunchKind.Setting, name, uri);
}
