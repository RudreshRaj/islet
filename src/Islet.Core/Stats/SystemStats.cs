using System.Globalization;

namespace Islet.Core.Stats;

// Raw counters as the OS reports them: CPU times in 100 ns ticks (kernel time includes idle), network in bytes.
public readonly record struct SystemSample(
    ulong IdleTicks,
    ulong KernelTicks,
    ulong UserTicks,
    ulong MemoryUsed,
    ulong MemoryTotal,
    ulong BytesReceived,
    ulong BytesSent,
    float? Gpu,
    TimeSpan Time);

public sealed class History(int capacity = 60)
{
    private readonly float[] _values = new float[capacity];
    private int _start;

    public int Count { get; private set; }
    public int Capacity => _values.Length;
    public float Latest => Count == 0 ? 0f : this[Count - 1];
    public float Max => Count == 0 ? 0f : Enumerable.Range(0, Count).Max(i => this[i]);

    public float this[int index] => _values[(_start + index) % _values.Length];

    public void Add(float value)
    {
        if (Count < _values.Length)
        {
            _values[(_start + Count) % _values.Length] = value;
            Count++;
            return;
        }
        _values[_start] = value;
        _start = (_start + 1) % _values.Length;
    }
}

public sealed class SystemStats
{
    private SystemSample? _previous;

    public History Cpu { get; } = new();
    public History Gpu { get; } = new();
    public History Memory { get; } = new();
    public History Download { get; } = new();
    public History Upload { get; } = new();
    public bool HasGpu { get; private set; }
    public ulong MemoryUsed { get; private set; }
    public ulong MemoryTotal { get; private set; }

    public void Add(SystemSample sample)
    {
        MemoryUsed = sample.MemoryUsed;
        MemoryTotal = sample.MemoryTotal;
        Memory.Add(sample.MemoryTotal == 0 ? 0f : (float)sample.MemoryUsed / sample.MemoryTotal);
        if (sample.Gpu is { } gpu)
        {
            HasGpu = true;
            Gpu.Add(Math.Clamp(gpu, 0f, 1f));
        }

        if (_previous is { } previous && sample.Time > previous.Time)
        {
            Cpu.Add(CpuUsage(previous, sample));
            var seconds = (sample.Time - previous.Time).TotalSeconds;
            Download.Add((float)(Delta(previous.BytesReceived, sample.BytesReceived) / seconds));
            Upload.Add((float)(Delta(previous.BytesSent, sample.BytesSent) / seconds));
        }
        _previous = sample;
    }

    public static float CpuUsage(SystemSample before, SystemSample after)
    {
        var idle = Delta(before.IdleTicks, after.IdleTicks);
        var total = Delta(before.KernelTicks, after.KernelTicks) + Delta(before.UserTicks, after.UserTicks);
        return total == 0 ? 0f : Math.Clamp((float)(total - Math.Min(idle, total)) / total, 0f, 1f);
    }

    // Counters reset when an adapter reconnects; a negative step reads as no traffic rather than a huge spike.
    private static ulong Delta(ulong before, ulong after) => after >= before ? after - before : 0;

    public static string FormatBytes(double bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unit = 0;
        while (bytes >= 1024 && unit < units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }
        var format = bytes >= 100 || unit == 0 ? "0" : "0.0";
        return bytes.ToString(format, CultureInfo.InvariantCulture) + " " + units[unit];
    }

    public static string FormatRate(double bytesPerSecond) => FormatBytes(bytesPerSecond) + "/s";

    public static string FormatPercent(float fraction) => (fraction * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";
}
