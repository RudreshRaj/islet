using Islet.Core.Widgets;

namespace Islet.Core.Tests;

public class WidgetsTests
{
    [Theory]
    [InlineData(0, "Clear")]
    [InlineData(63, "Rain")]
    [InlineData(95, "Thunderstorm")]
    public void DescribesWeatherCodes(int code, string summary) => Assert.Equal(summary, new WeatherNow("X", 21.6, code, true).Summary);

    [Fact]
    public void RoundsTemperature() => Assert.Equal("22°", new WeatherNow("X", 21.6, 0, true).TemperatureText);
}
