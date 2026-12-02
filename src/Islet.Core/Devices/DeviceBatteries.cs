namespace Islet.Core.Devices;

public sealed record DeviceBattery(string Id, string Name, int Percent);

public enum DeviceAlertKind
{
    Connected,
    Low,
}

public readonly record struct DeviceAlert(DeviceAlertKind Kind, DeviceBattery Device);

public static class DeviceBatteries
{
    public const int LowPercent = 15;

    // Compares two readings: newly seen devices are "connected", and a device crossing the low mark is "low".
    // The first reading after start-up has no previous one and raises nothing.
    public static IReadOnlyList<DeviceAlert> Diff(IReadOnlyList<DeviceBattery>? previous, IReadOnlyList<DeviceBattery> current)
    {
        if (previous is null)
            return [];
        var before = previous.ToDictionary(d => d.Id);
        var alerts = new List<DeviceAlert>();
        foreach (var device in current)
        {
            if (!before.TryGetValue(device.Id, out var old))
                alerts.Add(new DeviceAlert(DeviceAlertKind.Connected, device));
            else if (old.Percent > LowPercent && device.Percent <= LowPercent)
                alerts.Add(new DeviceAlert(DeviceAlertKind.Low, device));
        }
        return alerts;
    }
}
