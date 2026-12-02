namespace Islet.Core.Settings;

public enum RuleBehaviour
{
    Normal,
    Slim,
    Hide,
}

public enum MonitorMode
{
    Primary,
    FollowActiveWindow,
}

public sealed record AppRule(string Process, RuleBehaviour Behaviour);

public sealed record HudSettings
{
    public bool Volume { get; init; } = true;
    public bool ReplaceVolumeFlyout { get; init; } = true;
    public bool Brightness { get; init; } = true;
    public bool LockKeys { get; init; } = true;
    public bool Power { get; init; } = true;
    public bool AudioDevice { get; init; } = true;
    public bool Microphone { get; init; } = true;
    public bool Copied { get; init; } = true;
}

public sealed record AppSettings
{
    public bool HideInFullscreen { get; init; } = true;
    public MonitorMode Monitor { get; init; } = MonitorMode.Primary;
    public bool PrivacyDots { get; init; } = true;
    public bool ExpandOnHover { get; init; } = true;
    public bool AutoHide { get; init; } = true;
    public bool GlassTaskbar { get; init; }
    public bool TaskbarAllDisplays { get; init; } = true;
    public bool AgentActivity { get; init; } = true;
    public bool Lyrics { get; init; }
    public string WeatherCity { get; init; } = "";
    public string WallpaperVideo { get; init; } = "";
    public bool AutoUpdate { get; init; } = true;

    // "" follows Windows; otherwise a culture name the app has strings for ("en", "hi").
    public string Language { get; init; } = "";
    public bool MirrorNotifications { get; init; } = true;
    public bool FpsCounter { get; init; } = true;
    public bool FpsOverlay { get; init; }
    public bool RecordSystemSound { get; init; } = true;
    public bool RecordMicrophone { get; init; }
    public bool StreamChat { get; init; } = true;
    public string TwitchChannel { get; init; } = "";
    public string YouTubeChat { get; init; } = "";
    public string YouTubeApiKey { get; init; } = "";

    // 0 = clear glass, 1 = solid black.
    public float GlassTint { get; init; } = 0.7f;

    public string MicrophoneMuteHotkey { get; init; } = "Ctrl+Alt+M";
    public bool ClipboardHistory { get; init; } = true;
    public string ClipboardHotkey { get; init; } = "Ctrl+Alt+V";
    public string BrightnessUpHotkey { get; init; } = "Ctrl+Alt+PageUp";
    public string BrightnessDownHotkey { get; init; } = "Ctrl+Alt+PageDown";
    public bool Launcher { get; init; } = true;
    public string LauncherHotkey { get; init; } = "Alt+Space";

    // Folders the launcher indexes itself, besides the Windows Search index. Null until the user edits the list:
    // then the top-level folders of each drive that pass SearchFolders.IsDefaultRoot are used.
    public IReadOnlyList<string>? LauncherFolders { get; init; }

    public HudSettings Huds { get; init; } = new();
    public Widgets.FocusSettings Focus { get; init; } = new();
    public IReadOnlyList<AppRule> Rules { get; init; } = [];

    public RuleBehaviour BehaviourFor(string? processName)
    {
        if (string.IsNullOrEmpty(processName))
            return RuleBehaviour.Normal;
        var name = Normalize(processName);
        foreach (var rule in Rules)
        {
            if (Normalize(rule.Process) == name)
                return rule.Behaviour;
        }
        return RuleBehaviour.Normal;
    }

    private static string Normalize(string process)
    {
        var name = Path.GetFileName(process.Trim()).ToLowerInvariant();
        return name.EndsWith(".exe", StringComparison.Ordinal) ? name[..^4] : name;
    }
}
