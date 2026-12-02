using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using Islet.Core.Streams;

namespace Islet.App.Services;

internal enum ChatState
{
    Connecting,
    Connected,
    Offline,
    Problem,
}

internal sealed record ChatStatus(ChatState State, string Text);

// Reads Twitch chat anonymously over IRC and YouTube chat through the Data API, each on its own loop that reconnects
// with backoff. Callbacks arrive on worker threads.
internal sealed class ChatService(Action<ChatMessage> onMessage, Action<ChatSource, ChatStatus?> onStatus) : IDisposable
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MinYouTubePoll = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan YouTubeVideoRetry = TimeSpan.FromMinutes(5);

    // A channel search costs 100 of the key's 10,000 daily quota units, so finding a channel's stream is rarely retried.
    private static readonly TimeSpan YouTubeSearchRetry = TimeSpan.FromMinutes(20);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private (string? Channel, CancellationTokenSource? Stop) _twitch;
    private (YouTubeTarget? Target, string Key, CancellationTokenSource? Stop) _youtube = (null, "", null);

    public void Apply(string? twitchChannel, YouTubeTarget? youtube, string youtubeKey)
    {
        if (twitchChannel != _twitch.Channel)
        {
            _twitch.Stop?.Cancel();
            _twitch = (twitchChannel, null);
            onStatus(ChatSource.Twitch, null);
            if (twitchChannel is not null)
            {
                var stop = new CancellationTokenSource();
                _twitch.Stop = stop;
                _ = Task.Run(() => RunTwitchAsync(twitchChannel, stop.Token));
            }
        }

        if (youtube != _youtube.Target || youtubeKey != _youtube.Key)
        {
            _youtube.Stop?.Cancel();
            _youtube = (youtube, youtubeKey, null);
            onStatus(ChatSource.YouTube, null);
            if (youtube is { } target)
            {
                if (youtubeKey.Length == 0)
                {
                    onStatus(ChatSource.YouTube, new ChatStatus(ChatState.Problem, Strings.Chat_YouTubeNeedsKey));
                    return;
                }
                var stop = new CancellationTokenSource();
                _youtube.Stop = stop;
                _ = Task.Run(() => RunYouTubeAsync(target, youtubeKey, stop.Token));
            }
        }
    }

    public void Dispose()
    {
        _twitch.Stop?.Cancel();
        _youtube.Stop?.Cancel();
        _http.Dispose();
    }

    private async Task RunTwitchAsync(string channel, CancellationToken stop)
    {
        var backoff = TimeSpan.FromSeconds(2);
        while (!stop.IsCancellationRequested)
        {
            try
            {
                onStatus(ChatSource.Twitch, new ChatStatus(ChatState.Connecting, Loc.F(Strings.Chat_ConnectingTo, channel)));
                using var socket = new ClientWebSocket();
                await socket.ConnectAsync(new Uri(TwitchIrc.Url), stop);
                foreach (var command in TwitchIrc.Handshake(channel, Random.Shared.Next(10000, 99999)))
                    await SendAsync(socket, command, stop);
                if (await ReadTwitchAsync(socket, channel, stop))
                    backoff = TimeSpan.FromSeconds(2);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is WebSocketException or IOException or HttpRequestException)
            {
                onStatus(ChatSource.Twitch, new ChatStatus(ChatState.Problem, Strings.Chat_TwitchRetrying));
            }

            await Task.Delay(backoff, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, MaxBackoff.Ticks));
        }
    }

    // Returns whether the channel was joined, so a drop after a good session reconnects quickly.
    private async Task<bool> ReadTwitchAsync(ClientWebSocket socket, string channel, CancellationToken stop)
    {
        var joined = false;
        var buffer = new byte[16 * 1024];
        var decoder = Encoding.UTF8.GetDecoder();
        var chars = new char[Encoding.UTF8.GetMaxCharCount(buffer.Length)];
        var pending = new StringBuilder();
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, stop);
            if (result.MessageType == WebSocketMessageType.Close)
                break;
            var count = decoder.GetChars(buffer, 0, result.Count, chars, 0);
            pending.Append(chars, 0, count);
            if (!result.EndOfMessage)
                continue;

            foreach (var raw in pending.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
            {
                var line = TwitchIrc.Parse(raw, DateTimeOffset.Now);
                switch (line.Kind)
                {
                    case TwitchLineKind.Ping:
                        await SendAsync(socket, $"PONG {line.Payload}", stop);
                        break;
                    case TwitchLineKind.Joined:
                        joined = true;
                        onStatus(ChatSource.Twitch, new ChatStatus(ChatState.Connected, $"#{channel}"));
                        break;
                    case TwitchLineKind.Message:
                        onMessage(line.Message!);
                        break;
                    case TwitchLineKind.Reconnect:
                        return joined;
                }
            }
            pending.Clear();
        }
        return joined;
    }

    private static Task SendAsync(ClientWebSocket socket, string line, CancellationToken stop) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(line + "\r\n"), WebSocketMessageType.Text, true, stop);

    private async Task RunYouTubeAsync(YouTubeTarget target, string key, CancellationToken stop)
    {
        var backoff = TimeSpan.FromSeconds(5);
        while (!stop.IsCancellationRequested)
        {
            var wait = backoff;
            try
            {
                onStatus(ChatSource.YouTube, new ChatStatus(ChatState.Connecting, Strings.Chat_FindingYouTube));
                var (videoId, searched) = await FindVideoAsync(target, key, stop);
                var chatId = videoId is null ? null
                    : YouTubeChat.LiveChatIdFromVideos(await GetAsync($"videos?part=liveStreamingDetails&id={videoId}", key, stop));
                if (chatId is null)
                {
                    onStatus(ChatSource.YouTube, new ChatStatus(ChatState.Offline, target.Kind == YouTubeTargetKind.Video ? Strings.Chat_NoLiveChat : Strings.Chat_ChannelOffline));
                    wait = searched ? YouTubeSearchRetry : YouTubeVideoRetry;
                }
                else
                {
                    onStatus(ChatSource.YouTube, new ChatStatus(ChatState.Connected, Strings.Chat_YouTubeLive));
                    await PollYouTubeAsync(chatId, key, stop);
                    backoff = TimeSpan.FromSeconds(5);
                    wait = YouTubeVideoRetry;
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (YouTubeApiException e)
            {
                onStatus(ChatSource.YouTube, new ChatStatus(e.Fatal ? ChatState.Problem : ChatState.Offline, e.Message));
                wait = e.Fatal ? TimeSpan.FromHours(1) : YouTubeVideoRetry;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or System.Text.Json.JsonException)
            {
                onStatus(ChatSource.YouTube, new ChatStatus(ChatState.Problem, Strings.Chat_YouTubeRetrying));
                backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, MaxBackoff.Ticks));
            }

            await Task.Delay(wait, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task<(string? VideoId, bool Searched)> FindVideoAsync(YouTubeTarget target, string key, CancellationToken stop)
    {
        if (target.Kind == YouTubeTargetKind.Video)
            return (target.Value, false);
        var channelId = target.Kind == YouTubeTargetKind.Channel
            ? target.Value
            : YouTubeChat.ChannelIdFromChannels(await GetAsync($"channels?part=id&forHandle={Uri.EscapeDataString(target.Value)}", key, stop));
        if (channelId is null)
            throw new YouTubeApiException(Strings.Chat_YouTubeNotFound, fatal: true);
        var search = await GetAsync($"search?part=id&channelId={channelId}&eventType=live&type=video&maxResults=1", key, stop);
        return (YouTubeChat.VideoIdFromSearch(search), true);
    }

    private async Task PollYouTubeAsync(string chatId, string key, CancellationToken stop)
    {
        string? page = null;
        while (!stop.IsCancellationRequested)
        {
            var query = $"liveChat/messages?liveChatId={Uri.EscapeDataString(chatId)}&part=snippet,authorDetails&maxResults=200";
            if (page is not null)
                query += $"&pageToken={Uri.EscapeDataString(page)}";
            var result = YouTubeChat.ParseMessages(await GetAsync(query, key, stop));
            foreach (var message in result.Messages)
                onMessage(message);
            if (result.Ended)
                return;
            page = result.NextPageToken;
            await Task.Delay(result.PollAfter > MinYouTubePoll ? result.PollAfter : MinYouTubePoll, stop);
        }
    }

    private async Task<string> GetAsync(string query, string key, CancellationToken stop)
    {
        using var response = await _http.GetAsync($"{YouTubeChat.Api}{query}&key={Uri.EscapeDataString(key)}", stop);
        var body = await response.Content.ReadAsStringAsync(stop);
        if (response.IsSuccessStatusCode)
            return body;
        throw response.StatusCode switch
        {
            HttpStatusCode.Forbidden when body.Contains("quotaExceeded", StringComparison.Ordinal) => new YouTubeApiException(Strings.Chat_YouTubeQuota, fatal: true),
            HttpStatusCode.Forbidden when body.Contains("liveChatEnded", StringComparison.Ordinal) => new YouTubeApiException(Strings.Chat_Ended, fatal: false),
            HttpStatusCode.NotFound => new YouTubeApiException(Strings.Chat_Ended, fatal: false),
            HttpStatusCode.BadRequest or HttpStatusCode.Forbidden => new YouTubeApiException(Strings.Chat_YouTubeBadKey, fatal: true),
            _ => new HttpRequestException($"YouTube API {(int)response.StatusCode}"),
        };
    }

    private sealed class YouTubeApiException(string message, bool fatal) : Exception(message)
    {
        public bool Fatal { get; } = fatal;
    }
}
