using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Islet.Core.Stats;

namespace Islet.App.Services;

// Samples once a second on a pool thread and hands the raw counters to the island thread.
internal sealed partial class SystemStatsService(Action<SystemSample> onSample) : IDisposable
{
    private const uint PdhFmtDouble = 0x200;
    private const uint PdhMoreData = 0x800007D2;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private Timer? _timer;
    private nint _query;
    private nint _gpuCounter;
    private int _busy;

    public void Start()
    {
        // GPU load per engine; the 3D engines are what Task Manager's headline GPU number follows.
        if (PdhOpenQuery(null, 0, out _query) == 0
            && PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", 0, out _gpuCounter) == 0)
            PdhCollectQueryData(_query);
        else
            _gpuCounter = 0;
        _timer = new Timer(_ => Sample(), null, TimeSpan.Zero, Interval);
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
        if (_query != 0)
            PdhCloseQuery(_query);
        _query = 0;
    }

    private void Sample()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
            return;
        try
        {
            GetSystemTimes(out var idle, out var kernel, out var user);
            var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            GlobalMemoryStatusEx(ref memory);
            var (received, sent) = NetworkBytes();
            onSample(new SystemSample(idle, kernel, user, memory.TotalPhys - memory.AvailPhys, memory.TotalPhys,
                received, sent, GpuLoad(), _clock.Elapsed));
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    private static (ulong Received, ulong Sent) NetworkBytes()
    {
        ulong received = 0, sent = 0;
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up
                || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;
            var stats = adapter.GetIPStatistics();
            received += (ulong)stats.BytesReceived;
            sent += (ulong)stats.BytesSent;
        }
        return (received, sent);
    }

    private unsafe float? GpuLoad()
    {
        if (_gpuCounter == 0 || PdhCollectQueryData(_query) != 0)
            return null;
        uint size = 0;
        if (PdhGetFormattedCounterArray(_gpuCounter, PdhFmtDouble, ref size, out _, 0) != PdhMoreData || size == 0)
            return 0f;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_gpuCounter, PdhFmtDouble, ref size, out var count, buffer) != 0)
                return null;
            var items = (CounterItem*)buffer;
            double total = 0;
            for (var i = 0; i < count; i++)
            {
                if (items[i].Status == 0)
                    total += items[i].Value;
            }
            return (float)Math.Min(total, 100d) / 100f;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public nint Name;
        public uint Status;
        public double Value;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhOpenQuery(string? dataSource, nint userData, out nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounter(nint query, string path, nint userData, out nint counter);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static partial uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint bufferSize, out uint itemCount, nint buffer);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(nint query);
}
