using Islet.Core.Audio;
using Islet.Core.Rules;

namespace Islet.Core.Tests;

public class PowerAndPrivacyTests
{
    private static readonly PowerStatus OnBattery = new(true, false, 50);

    [Fact]
    public void First_reading_is_silent()
    {
        Assert.Null(PowerRules.Announce(null, OnBattery));
    }

    [Fact]
    public void Plugging_in_announces_charging()
    {
        var hud = PowerRules.Announce(OnBattery, OnBattery with { PluggedIn = true });

        Assert.Equal(HudKind.Power, hud?.Kind);
        Assert.True(hud!.Value.IsOn);
        Assert.Equal("Charging", hud.Value.Label);
        Assert.Equal(0.5f, hud.Value.Level);
    }

    [Fact]
    public void Unplugging_announces_battery()
    {
        var hud = PowerRules.Announce(OnBattery with { PluggedIn = true }, OnBattery);

        Assert.Equal("On battery", hud?.Label);
    }

    [Theory]
    [InlineData(21, 20, true)]
    [InlineData(20, 19, false)]
    [InlineData(11, 10, true)]
    [InlineData(6, 5, true)]
    [InlineData(60, 59, false)]
    public void Low_battery_fires_once_per_threshold(int before, int after, bool announces)
    {
        var hud = PowerRules.Announce(OnBattery with { Percent = before }, OnBattery with { Percent = after });

        Assert.Equal(announces, hud?.Label == "Low battery");
    }

    [Fact]
    public void Low_battery_is_quiet_while_charging()
    {
        var charging = OnBattery with { PluggedIn = true };

        Assert.Null(PowerRules.Announce(charging with { Percent = 21 }, charging with { Percent = 20 }));
    }

    [Fact]
    public void Desktop_without_battery_is_silent()
    {
        var desktop = new PowerStatus(false, true, 100);

        Assert.Null(PowerRules.Announce(desktop, desktop with { PluggedIn = false }));
    }

    private const long Boot = 133_000_000_000_000_000;

    [Theory]
    [InlineData(Boot + 10, 0, true)]
    [InlineData(Boot + 10, Boot + 20, false)]
    [InlineData(0, 0, false)]
    public void Device_in_use_when_stop_time_is_zero(long start, long stop, bool inUse)
    {
        Assert.Equal(inUse, PrivacyState.IsInUse(start, stop, Boot));
    }

    [Fact]
    public void Entry_left_by_a_crashed_process_is_ignored()
    {
        Assert.False(PrivacyState.IsInUse(Boot - 1_000, 0, Boot));
    }

    [Fact]
    public void Lock_hud_labels()
    {
        Assert.Equal("Caps Lock on", HudState.Lock(HudKind.CapsLock, true).Label);
        Assert.Equal("Num Lock off", HudState.Lock(HudKind.NumLock, false).Label);
        Assert.False(HudState.Lock(HudKind.CapsLock, true).ShowsLevel);
        Assert.True(HudState.Brightness(0.3f).ShowsLevel);
    }
}
