using Islet.Core.Devices;
using Windows.Devices.Enumeration;

namespace Islet.App.Services;

// Bluetooth headsets, earbuds, mice and keyboards that report battery do so through a device property Windows
// shows in Settings > Bluetooth & devices. Read every minute; that is how often those devices update it.
internal sealed partial class DeviceBatteryService(Action<IReadOnlyList<DeviceAlert>> onAlerts) : IDisposable
{
    private const string BatteryProperty = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private static readonly string[] Properties = [BatteryProperty];

    private Timer? _timer;
    private IReadOnlyList<DeviceBattery>? _last;
    private int _busy;

    public void Start() => _timer = new Timer(_ => _ = Poll(), null, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));

    public void Dispose() => _timer?.Dispose();

    public static async Task<IReadOnlyList<DeviceBattery>> QueryAsync()
    {
        try
        {
            var devices = await DeviceInformation.FindAllAsync(
                "System.Devices.Present:=System.StructuredQueryType.Boolean#True", Properties, DeviceInformationKind.Device);
            return [.. devices
                .Where(d => d.Properties.TryGetValue(BatteryProperty, out var value) && value is byte)
                .Select(d => new DeviceBattery(d.Id, d.Name, (byte)d.Properties[BatteryProperty]))
                .Concat(Controllers())
                .GroupBy(d => d.Name)
                .Select(g => g.First())
                .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // Xbox-style controllers report a coarse level (empty, low, medium, full) through XInput.
    private static IEnumerable<DeviceBattery> Controllers()
    {
        for (uint user = 0; user < 4; user++)
        {
            if (XInputGetBatteryInformation(user, 0, out var info) != 0 || info.Type is 0 or 1)
                continue;
            var percent = info.Level switch { 0 => 5, 1 => 30, 2 => 65, _ => 100 };
            yield return new DeviceBattery($"xinput:{user}", Loc.F(Strings.Devices_Controller, user + 1), percent);
        }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct BatteryInformation
    {
        public byte Type;
        public byte Level;
    }

    [System.Runtime.InteropServices.LibraryImport("xinput1_4.dll")]
    private static partial uint XInputGetBatteryInformation(uint userIndex, byte deviceType, out BatteryInformation information);

    private async Task Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
            return;
        try
        {
            var current = await QueryAsync();
            var alerts = DeviceBatteries.Diff(_last, current);
            _last = current;
            if (alerts.Count > 0)
                onAlerts(alerts);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }
}
