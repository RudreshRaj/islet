using System.ComponentModel;
using System.Diagnostics;
using Islet.Core.Rules;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.System.Registry;

namespace Islet.App.Services;

// Reads the same consent-store data Windows uses for its own mic/camera indicator, and re-reads it on every change.
internal sealed class PrivacyService(Action<PrivacyState> onChanged) : IDisposable
{
    private const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

    private readonly ManualResetEvent _stop = new(false);
    private Thread? _thread;

    public void Start()
    {
        _thread = new Thread(Watch) { IsBackground = true, Name = "PrivacyWatcher" };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop.Set();
        _thread?.Join(TimeSpan.FromSeconds(1));
        _stop.Dispose();
    }

    private void Watch()
    {
        using var root = Registry.CurrentUser.OpenSubKey(ConsentStore);
        if (root is null)
            return;

        using var changed = new AutoResetEvent(false);
        PrivacyState? last = null;
        while (true)
        {
            var filter = REG_NOTIFY_FILTER.REG_NOTIFY_CHANGE_LAST_SET | REG_NOTIFY_FILTER.REG_NOTIFY_CHANGE_NAME;
            if (PInvoke.RegNotifyChangeKeyValue(root.Handle, true, filter, changed.SafeWaitHandle, true) != 0)
                return;

            var state = new PrivacyState(InUse(root, "microphone"), InUse(root, "webcam"));
            if (state != last)
            {
                last = state;
                onChanged(state);
            }

            if (WaitHandle.WaitAny([changed, _stop]) == 1)
                return;
        }
    }

    private static bool InUse(RegistryKey root, string capability)
    {
        using var key = root.OpenSubKey(capability);
        if (key is null)
            return false;

        var bootTime = DateTime.Now.AddMilliseconds(-Environment.TickCount64).ToFileTime();
        foreach (var name in key.GetSubKeyNames())
        {
            using var app = key.OpenSubKey(name);
            if (app is null || name.StartsWith("Islet_", StringComparison.Ordinal))
                continue;
            if (name == "NonPackaged")
            {
                foreach (var exe in app.GetSubKeyNames())
                {
                    if (exe.EndsWith("#Islet.exe", StringComparison.OrdinalIgnoreCase))
                        continue;
                    using var entry = app.OpenSubKey(exe);
                    if (entry is not null && IsActive(entry, OldestRunning(exe)))
                        return true;
                }
            }
            else if (IsActive(app, bootTime))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsActive(RegistryKey entry, long? holderStartedAt) =>
        holderStartedAt is { } started &&
        PrivacyState.IsInUse(entry.GetValue("LastUsedTimeStart") as long? ?? 0, entry.GetValue("LastUsedTimeStop") as long? ?? 0, started);

    // Entry names are the exe path with '#' for '\'. Returns null when no such process is running.
    private static long? OldestRunning(string entryName)
    {
        var processName = Path.GetFileNameWithoutExtension(entryName.Replace('#', '\\'));
        long? oldest = null;
        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                try
                {
                    var started = process.StartTime.ToFileTime();
                    if (oldest is null || started < oldest)
                        oldest = started;
                }
                catch (Win32Exception)
                {
                    // Elevated or protected process: its start time is not readable from here.
                }
            }
        }
        return oldest;
    }
}
