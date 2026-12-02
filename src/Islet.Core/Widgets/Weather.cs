namespace Islet.Core.Widgets;

public sealed record WeatherNow(string Place, double Temperature, int Code, bool IsDay)
{
    // WMO weather interpretation codes, as used by Open-Meteo.
    public string Summary => Code switch
    {
        0 => UiText.Get("Weather_Clear", "Clear"),
        1 => UiText.Get("Weather_MostlyClear", "Mostly clear"),
        2 => UiText.Get("Weather_PartlyCloudy", "Partly cloudy"),
        3 => UiText.Get("Weather_Overcast", "Overcast"),
        45 or 48 => UiText.Get("Weather_Fog", "Fog"),
        51 or 53 or 55 or 56 or 57 => UiText.Get("Weather_Drizzle", "Drizzle"),
        61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => UiText.Get("Weather_Rain", "Rain"),
        71 or 73 or 75 or 77 or 85 or 86 => UiText.Get("Weather_Snow", "Snow"),
        95 or 96 or 99 => UiText.Get("Weather_Thunderstorm", "Thunderstorm"),
        _ => "—",
    };

    public string TemperatureText => $"{Math.Round(Temperature):0}°";
}
