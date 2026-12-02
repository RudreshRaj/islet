namespace Islet.Core.Controls;

public enum QuickTile
{
    Wifi,
    Bluetooth,
    Speaker,
    Microphone,
    PowerMode,
    NightLight,
    Lock,
    Sleep,
    Screenshot,
    Snip,
    CopyText,
    Record,
}

public enum PowerMode
{
    Efficiency,
    Balanced,
    Performance,
}

// Null means the machine has no such device (no Wi-Fi adapter, no Bluetooth radio, no battery).
public sealed record ControlsState(
    bool? WifiOn = null,
    bool? BluetoothOn = null,
    bool SpeakerMuted = false,
    bool MicrophoneMuted = false,
    PowerMode? Power = null,
    int? BatteryPercent = null,
    bool Charging = false,
    string? Network = null,
    TimeSpan? Recording = null)
{
    public bool IsActive(QuickTile tile) => tile switch
    {
        QuickTile.Wifi => WifiOn == true,
        QuickTile.Bluetooth => BluetoothOn == true,
        QuickTile.Speaker => !SpeakerMuted,
        QuickTile.Microphone => !MicrophoneMuted,
        QuickTile.PowerMode => Power is PowerMode.Performance,
        QuickTile.Record => Recording is not null,
        _ => false,
    };

    public bool IsAvailable(QuickTile tile) => tile switch
    {
        QuickTile.Wifi => WifiOn is not null,
        QuickTile.Bluetooth => BluetoothOn is not null,
        QuickTile.PowerMode => Power is not null,
        _ => true,
    };

    public string Label(QuickTile tile) => tile switch
    {
        QuickTile.Wifi => UiText.Get("Tile_Wifi", "Wi-Fi"),
        QuickTile.Bluetooth => UiText.Get("Tile_Bluetooth", "Bluetooth"),
        QuickTile.Speaker => SpeakerMuted ? UiText.Get("Tile_Muted", "Muted") : UiText.Get("Tile_Sound", "Sound"),
        QuickTile.Microphone => MicrophoneMuted ? UiText.Get("Tile_MicOff", "Mic off") : UiText.Get("Tile_MicOn", "Mic on"),
        QuickTile.PowerMode => Power switch
        {
            PowerMode.Efficiency => UiText.Get("Tile_Efficiency", "Efficiency"),
            PowerMode.Performance => UiText.Get("Tile_Performance", "Performance"),
            _ => UiText.Get("Tile_Balanced", "Balanced"),
        },
        QuickTile.NightLight => UiText.Get("Tile_NightLight", "Night light"),
        QuickTile.Lock => UiText.Get("Tile_Lock", "Lock"),
        QuickTile.Screenshot => UiText.Get("Tile_Screenshot", "Screenshot"),
        QuickTile.Snip => UiText.Get("Tile_Snip", "Snip"),
        QuickTile.CopyText => UiText.Get("Tile_CopyText", "Copy text"),
        QuickTile.Record => Recording is { } elapsed ? UiText.Format("Tile_StopRecording", "Stop {0}", Widgets.FocusTimer.Format(elapsed)) : UiText.Get("Tile_Record", "Record"),
        _ => UiText.Get("Tile_Sleep", "Sleep"),
    };

    public static PowerMode Next(PowerMode mode) => mode switch
    {
        PowerMode.Efficiency => PowerMode.Balanced,
        PowerMode.Balanced => PowerMode.Performance,
        _ => PowerMode.Efficiency,
    };
}
