namespace Islet.Core.Audio;

public enum HudKind
{
    Volume,
    Microphone,
    Brightness,
    CapsLock,
    NumLock,
    Power,
    AudioDevice,
    Copied,
    Agent,
    Timer,
    Notification,
}

// IsOn means: volume / mic not muted, lock key enabled, power plugged in.
public readonly record struct HudState(HudKind Kind, float Level = 0f, bool IsOn = true, string? Label = null)
{
    public bool ShowsLevel => Kind is HudKind.Volume or HudKind.Brightness or HudKind.Power;

    public static HudState Volume(float level, bool muted) => new(HudKind.Volume, level, !muted);

    public static HudState Microphone(bool muted) => new(HudKind.Microphone, IsOn: !muted, Label: muted ? UiText.Get("Hud_MicrophoneMuted", "Microphone muted") : UiText.Get("Hud_MicrophoneOn", "Microphone on"));

    public static HudState Brightness(float level) => new(HudKind.Brightness, level);

    public static HudState Lock(HudKind kind, bool on) =>
        new(kind, IsOn: on, Label: (kind, on) switch
        {
            (HudKind.CapsLock, true) => UiText.Get("Hud_CapsLockOn", "Caps Lock on"),
            (HudKind.CapsLock, false) => UiText.Get("Hud_CapsLockOff", "Caps Lock off"),
            (_, true) => UiText.Get("Hud_NumLockOn", "Num Lock on"),
            _ => UiText.Get("Hud_NumLockOff", "Num Lock off"),
        });

    public static HudState AudioDevice(string name) => new(HudKind.AudioDevice, Label: name);

    public static HudState Copied(string preview) => new(HudKind.Copied, Label: preview);

    public static HudState Notification(string app, string title) =>
        new(HudKind.Notification, Label: title.Length > 0 ? $"{app} · {title}" : app);

    public static HudState Timer(string label) => new(HudKind.Timer, Label: label);

    // IsOn: the agent is waiting for the user (rather than having finished).
    public static HudState Agent(string project, string detail, bool needsInput) => new(HudKind.Agent, IsOn: needsInput, Label: $"{project} · {detail}");
}
