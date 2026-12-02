using System.Management;
using Islet.Core.Audio;

namespace Islet.App.Services;

// Laptop panels report brightness changes (keys, Settings, auto-brightness) through WMI.
internal sealed class BrightnessService(Action<HudState> onHud) : IDisposable
{
    private ManagementEventWatcher? _watcher;

    public void Start()
    {
        try
        {
            _watcher = new ManagementEventWatcher(
                new ManagementScope(@"root\WMI"),
                new EventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
            _watcher.EventArrived += OnEvent;
            _watcher.Start();
        }
        catch (ManagementException)
        {
            // Desktops with external monitors only: no WMI brightness provider.
            _watcher?.Dispose();
            _watcher = null;
        }
    }

    // Built-in panel only; null when there is none (desktops with external monitors).
    public static int? Read()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (var item in searcher.Get())
            {
                using (item)
                    return item["CurrentBrightness"] is byte level ? level : null;
            }
        }
        catch (ManagementException)
        {
        }
        return null;
    }

    public static void Set(int percent)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
            foreach (ManagementObject item in searcher.Get())
            {
                using (item)
                    item.InvokeMethod("WmiSetBrightness", [(uint)1, (byte)Math.Clamp(percent, 0, 100)]);
            }
        }
        catch (ManagementException)
        {
        }
    }

    public void Dispose()
    {
        if (_watcher is null)
            return;
        _watcher.EventArrived -= OnEvent;
        _watcher.Stop();
        _watcher.Dispose();
    }

    private void OnEvent(object sender, EventArrivedEventArgs e)
    {
        if (e.NewEvent["Brightness"] is byte level)
            onHud(HudState.Brightness(level / 100f));
    }
}
