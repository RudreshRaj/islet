using Islet.Core.Stats;

namespace Islet.Core.Tests;

public class SystemStatsTests
{
    private static SystemSample Sample(ulong idle, ulong kernel, ulong user, ulong rx, ulong tx, double seconds, float? gpu = null) =>
        new(idle, kernel, user, 4, 16, rx, tx, gpu, TimeSpan.FromSeconds(seconds));

    [Fact]
    public void CpuUsageIsBusyShareOfKernelPlusUser()
    {
        // 1000 ticks elapsed (800 kernel incl. 600 idle, 200 user): 400 busy.
        var usage = SystemStats.CpuUsage(Sample(0, 0, 0, 0, 0, 0), Sample(600, 800, 200, 0, 0, 1));
        Assert.Equal(0.4f, usage, 3);
    }

    [Fact]
    public void RatesAreBytesPerSecondAndCounterResetsReadAsZero()
    {
        var stats = new SystemStats();
        stats.Add(Sample(0, 0, 0, 1000, 500, 0));
        stats.Add(Sample(0, 10, 0, 3000, 1500, 2));
        Assert.Equal(1000f, stats.Download.Latest);
        Assert.Equal(500f, stats.Upload.Latest);

        stats.Add(Sample(0, 20, 0, 10, 10, 3));
        Assert.Equal(0f, stats.Download.Latest);
    }

    [Fact]
    public void FirstSampleOnlyFillsMemoryAndGpu()
    {
        var stats = new SystemStats();
        stats.Add(Sample(0, 0, 0, 0, 0, 0, gpu: 0.25f));
        Assert.Equal(0, stats.Cpu.Count);
        Assert.Equal(0.25f, stats.Memory.Latest);
        Assert.True(stats.HasGpu);
        Assert.Equal(0.25f, stats.Gpu.Latest);
    }

    [Fact]
    public void HistoryKeepsTheNewestValues()
    {
        var history = new History(3);
        foreach (var v in new[] { 1f, 2f, 3f, 4f, 5f })
            history.Add(v);
        Assert.Equal(3, history.Count);
        Assert.Equal([3f, 4f, 5f], Enumerable.Range(0, 3).Select(i => history[i]));
        Assert.Equal(5f, history.Max);
    }

    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(150 * 1024 * 1024, "150 MB")]
    public void FormatsBytes(double bytes, string expected) => Assert.Equal(expected, SystemStats.FormatBytes(bytes));
}
