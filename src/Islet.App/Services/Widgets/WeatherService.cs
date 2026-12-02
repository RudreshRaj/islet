using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using Islet.Core.Widgets;

namespace Islet.App.Services;

// Current weather from Open-Meteo (free, no key) for the city typed in Settings; nothing is sent until one is set.
internal sealed class WeatherService(Action<WeatherNow?> onWeather) : IDisposable
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(30);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private Timer? _timer;
    private string _city = "";
    private (string Name, double Lat, double Lon)? _place;

    public void SetCity(string city)
    {
        city = city.Trim();
        if (city == _city)
            return;
        _city = city;
        _place = null;
        _timer?.Dispose();
        _timer = null;
        if (city.Length == 0)
        {
            onWeather(null);
            return;
        }
        _timer = new Timer(_ => _ = Update(city), null, TimeSpan.Zero, Refresh);
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _http.Dispose();
    }

    private async Task Update(string city)
    {
        try
        {
            _place ??= await Geocode(city);
            if (_place is not { } place || city != _city)
                return;
            var url = string.Create(CultureInfo.InvariantCulture,
                $"https://api.open-meteo.com/v1/forecast?latitude={place.Lat:0.###}&longitude={place.Lon:0.###}&current=temperature_2m,weather_code,is_day");
            using var doc = JsonDocument.Parse(await _http.GetStringAsync(url));
            var current = doc.RootElement.GetProperty("current");
            onWeather(new WeatherNow(place.Name, current.GetProperty("temperature_2m").GetDouble(),
                current.GetProperty("weather_code").GetInt32(), current.GetProperty("is_day").GetInt32() == 1));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Offline or an unknown city: keep showing the last reading.
        }
    }

    private async Task<(string, double, double)?> Geocode(string city)
    {
        using var doc = JsonDocument.Parse(await _http.GetStringAsync(
            $"https://geocoding-api.open-meteo.com/v1/search?count=1&name={Uri.EscapeDataString(city)}"));
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            return null;
        var first = results[0];
        return (first.GetProperty("name").GetString() ?? city, first.GetProperty("latitude").GetDouble(), first.GetProperty("longitude").GetDouble());
    }
}
