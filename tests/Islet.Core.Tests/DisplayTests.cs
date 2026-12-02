using Islet.Core.Display;

namespace Islet.Core.Tests;

public class DisplayTests
{
    [Theory]
    [InlineData(50u, 100u, 50)]
    [InlineData(25u, 50u, 50)]
    [InlineData(120u, 100u, 100)]
    [InlineData(10u, 0u, 0)]
    public void Converts_monitor_scale_to_percent(uint current, uint maximum, int percent) =>
        Assert.Equal(percent, BrightnessLevel.ToPercent(current, maximum));

    [Theory]
    [InlineData(50, 100u, 50u)]
    [InlineData(50, 255u, 128u)]
    [InlineData(140, 100u, 100u)]
    [InlineData(-5, 100u, 0u)]
    public void Converts_percent_to_monitor_scale(int percent, uint maximum, uint value) =>
        Assert.Equal(value, BrightnessLevel.FromPercent(percent, maximum));

    [Theory]
    [InlineData(47, 10, 50)]
    [InlineData(50, 10, 60)]
    [InlineData(47, -10, 40)]
    [InlineData(50, -10, 40)]
    [InlineData(95, 10, 100)]
    [InlineData(3, -10, 0)]
    public void Steps_snap_to_the_grid(int percent, int step, int expected) =>
        Assert.Equal(expected, BrightnessLevel.Step(percent, step));
}
