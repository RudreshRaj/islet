using Islet.Core.Display;
using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Graphics.Gdi;

namespace Islet.App.Services;

// Brightness of the display a window or the island is on: external monitors over DDC/CI (VCP code 0x10),
// otherwise the built-in panel through WMI. DDC is a slow I2C bus (tens of milliseconds per call, and monitors
// misbehave when written to concurrently), so every call runs on one background queue and only the latest
// requested level per monitor is written.
internal static class DisplayBrightness
{
    private const byte BrightnessCode = 0x10;

    private static readonly SemaphoreSlim Bus = new(1, 1);
    private static readonly Lock Sync = new();
    private static readonly Dictionary<nint, int> Pending = [];
    private static readonly Dictionary<nint, int> Known = [];

    public static Task<int?> ReadAsync(HMONITOR monitor) => OnBus(() =>
    {
        var level = ReadDdc(monitor) ?? BrightnessService.Read();
        if (level is { } l)
        {
            lock (Sync)
                Known[monitor] = l;
        }
        return level;
    });

    public static void Set(HMONITOR monitor, int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        bool flush;
        lock (Sync)
        {
            flush = Pending.Count == 0;
            Pending[monitor] = percent;
            Known[monitor] = percent;
        }
        if (flush)
            _ = OnBus(Flush);
    }

    // For the brightness hotkeys. Returns the new level, or null when the display has no brightness control.
    public static async Task<int?> StepAsync(HMONITOR monitor, int step)
    {
        int? current;
        lock (Sync)
            current = Known.TryGetValue(monitor, out var known) ? known : null;
        current ??= await ReadAsync(monitor);
        if (current is not { } level)
            return null;
        var next = BrightnessLevel.Step(level, step);
        Set(monitor, next);
        return next;
    }

    private static bool Flush()
    {
        while (true)
        {
            KeyValuePair<nint, int> next;
            lock (Sync)
            {
                if (Pending.Count == 0)
                    return true;
                next = Pending.First();
                Pending.Remove(next.Key);
            }
            if (!WriteDdc((HMONITOR)next.Key, next.Value))
                BrightnessService.Set(next.Value);
        }
    }

    private static async Task<T> OnBus<T>(Func<T> work)
    {
        await Bus.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(work).ConfigureAwait(false);
        }
        finally
        {
            Bus.Release();
        }
    }

    private static int? ReadDdc(HMONITOR monitor) => WithPhysical(monitor, handle =>
        PInvoke.GetVCPFeatureAndVCPFeatureReply(handle, BrightnessCode, out _, out var current, out var maximum) != 0 && maximum > 0
            ? BrightnessLevel.ToPercent(current, maximum)
            : (int?)null);

    private static bool WriteDdc(HMONITOR monitor, int percent) => WithPhysical(monitor, handle =>
        PInvoke.GetVCPFeatureAndVCPFeatureReply(handle, BrightnessCode, out _, out _, out var maximum) != 0 && maximum > 0
            && PInvoke.SetVCPFeature(handle, BrightnessCode, BrightnessLevel.FromPercent(percent, maximum)) != 0
            ? true
            : (bool?)null) ?? false;

    // A monitor can expose several physical monitors (rare); the first one that answers wins.
    private static T? WithPhysical<T>(HMONITOR monitor, Func<Microsoft.Win32.SafeHandles.SafeFileHandle, T?> action) where T : struct
    {
        if (!PInvoke.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count == 0)
            return null;
        var monitors = new PHYSICAL_MONITOR[count];
        if (!PInvoke.GetPhysicalMonitorsFromHMONITOR(monitor, monitors))
            return null;
        try
        {
            foreach (var physical in monitors)
            {
                using var handle = new Microsoft.Win32.SafeHandles.SafeFileHandle(physical.hPhysicalMonitor, ownsHandle: false);
                if (action(handle) is { } result)
                    return result;
            }
            return null;
        }
        finally
        {
            PInvoke.DestroyPhysicalMonitors(monitors);
        }
    }
}
