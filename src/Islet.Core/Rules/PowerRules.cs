using Islet.Core.Audio;

namespace Islet.Core.Rules;

public readonly record struct PowerStatus(bool HasBattery, bool PluggedIn, int Percent);

public static class PowerRules
{
    public static readonly int[] LowBatteryThresholds = [20, 10, 5];

    // Returns the HUD to show for a power change, or null when nothing worth announcing happened.
    public static HudState? Announce(PowerStatus? previous, PowerStatus current)
    {
        if (!current.HasBattery || previous is not { } before)
            return null;

        var level = current.Percent / 100f;
        if (before.PluggedIn != current.PluggedIn)
            return new HudState(HudKind.Power, level, current.PluggedIn, current.PluggedIn ? UiText.Get("Hud_Charging", "Charging") : UiText.Get("Hud_OnBattery", "On battery"));

        if (!current.PluggedIn && LowBatteryThresholds.Any(t => before.Percent > t && current.Percent <= t))
            return new HudState(HudKind.Power, level, false, UiText.Get("Hud_LowBattery", "Low battery"));

        return null;
    }
}
