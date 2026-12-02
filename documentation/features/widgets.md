# Today tab: clock, calendar, weather, focus timer

## What the user sees

- **Today tab:** large time and date, the next calendar event, and the current weather (temperature, summary and place) for the city set in Settings.
- **Focus timer card:** the Pomodoro timer with start / pause, skip and reset; clicking the card opens the Focus view. See [focus-timer.md](focus-timer.md).

## How it works

- `WeatherService` geocodes the city with Open-Meteo, then fetches the current conditions every 30 minutes. Nothing is sent until a city is set. `WeatherNow` (Core) maps the weather codes to a summary.
- `CalendarReader` reads the next event from the Windows appointments store every 5 minutes. It needs the package identity.

## Key files

- `src/Islet.Core/Widgets/Weather.cs` (`WeatherNow`)
- `src/Islet.App/Services/Widgets/WeatherService.cs`, `CalendarReader.cs`
- `src/Islet.App/Window/IslandWindow.Widgets.cs`
- `src/Islet.App/Scene/IslandScene.Today.cs`

## Settings

Media and widgets > Weather city (empty turns weather off). The focus timer's settings are described in [focus-timer.md](focus-timer.md).

## Testing by hand

1. Set a city: weather appears within a few seconds.
2. Add an event in the Windows Calendar store for the next hour.

## Known limits

- The calendar shows only accounts added to Windows' own calendar store. The new Outlook does not write there.
