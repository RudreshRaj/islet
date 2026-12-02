using Islet.Core.Devices;

namespace Islet.Core.Tests;

public class DeviceBatteriesTests
{
    private static readonly DeviceBattery Buds = new("a", "Buds", 80);

    [Fact]
    public void FirstReadingRaisesNothing() => Assert.Empty(DeviceBatteries.Diff(null, [Buds]));

    [Fact]
    public void NewDeviceIsConnected()
    {
        var alert = Assert.Single(DeviceBatteries.Diff([], [Buds]));
        Assert.Equal(DeviceAlertKind.Connected, alert.Kind);
    }

    [Fact]
    public void CrossingTheLowMarkAlertsOnce()
    {
        var low = Buds with { Percent = 15 };
        Assert.Equal(DeviceAlertKind.Low, Assert.Single(DeviceBatteries.Diff([Buds], [low])).Kind);
        Assert.Empty(DeviceBatteries.Diff([low], [low with { Percent = 10 }]));
    }
}
