using System.Net.Http;
using System.Text.Json;
using Islet.Core.Media;

namespace Islet.App.Services;

// Synced lyrics from LRCLIB (https://lrclib.net), a free public database. Only the song's title, artist and
// length are sent, and only when the user has turned lyrics on.
internal sealed class LyricsService : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly Dictionary<string, Lyrics?> _cache = [];
    private CancellationTokenSource? _pending;

    public LyricsService() => _http.DefaultRequestHeaders.UserAgent.ParseAdd("Islet/1.0");

    public void Request(string title, string artist, TimeSpan duration, Action<Lyrics?> done)
    {
        var key = $"{artist}\n{title}";
        if (_cache.TryGetValue(key, out var cached))
        {
            done(cached);
            return;
        }
        _pending?.Cancel();
        var cancel = _pending = new CancellationTokenSource();
        _ = Fetch(key, title, artist, duration, done, cancel.Token);
    }

    public void Dispose()
    {
        _pending?.Cancel();
        _http.Dispose();
    }

    private async Task Fetch(string key, string title, string artist, TimeSpan duration, Action<Lyrics?> done, CancellationToken cancel)
    {
        Lyrics? lyrics = null;
        try
        {
            var url = $"https://lrclib.net/api/get?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}";
            if (duration > TimeSpan.Zero)
                url += $"&duration={(int)Math.Round(duration.TotalSeconds)}";
            using var response = await _http.GetAsync(url, cancel);
            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
                if (doc.RootElement.TryGetProperty("syncedLyrics", out var synced) && synced.ValueKind == JsonValueKind.String)
                    lyrics = Lyrics.Parse(synced.GetString());
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (cancel.IsCancellationRequested)
                return;
        }
        _cache[key] = lyrics;
        done(lyrics);
    }
}
