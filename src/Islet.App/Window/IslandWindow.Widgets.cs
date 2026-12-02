using Islet.App.Services;
using Islet.Core.Audio;
using Islet.Core.Island;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    private Islet.Core.Widgets.WeatherNow? _weather;
    private WeatherService? _weatherService;
    private FpsService? _fps;
    private FpsReading? _fpsReading;
    private readonly FpsOverlay _fpsOverlay = new();
    private NextEvent? _nextEvent;
    private int _calendarTicks;

    private void ApplyFpsSettings(bool counter, bool overlay)
    {
        if (counter && _fps is null)
        {
            _fps = new FpsService(reading => Post(() =>
            {
                _fpsReading = reading;
                if (_settings.FpsOverlay)
                    _fpsOverlay.Show(reading);
                if (_island.Mode == IslandMode.Expanded && _island.Panel == IslandPanel.Stats)
                    _dirty = true;
            }));
            _fps.Start();
        }
        else if (!counter && _fps is not null)
        {
            _fps.Dispose();
            _fps = null;
            _fpsReading = null;
        }
        if (!counter || !overlay)
            _fpsOverlay.Show(null);
    }

    private async Task RefreshCalendarAsync()
    {
        if (Demo)
            return;
        var next = await CalendarReader.NextAsync();
        Post(() => Change(() => _nextEvent = next));
    }
}
