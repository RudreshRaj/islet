using System.Text.Json;
using System.Text.RegularExpressions;

namespace Islet.Core.Streams;

public enum YouTubeTargetKind
{
    Video,
    Handle,
    Channel,
}

public readonly record struct YouTubeTarget(YouTubeTargetKind Kind, string Value);

public sealed record YouTubePage(IReadOnlyList<ChatMessage> Messages, string? NextPageToken, TimeSpan PollAfter, bool Ended);

// YouTube live chat through the official Data API v3, which needs an API key from Google Cloud.
public static partial class YouTubeChat
{
    public const string Api = "https://www.googleapis.com/youtube/v3/";

    // A watch / live / youtu.be URL or a bare 11-character id, a @handle (or its URL), or a /channel/UC... URL.
    public static YouTubeTarget? ParseTarget(string input)
    {
        var s = input.Trim();
        if (s.Length == 0)
            return null;
        if (VideoUrl().Match(s) is { Success: true } video)
            return new YouTubeTarget(YouTubeTargetKind.Video, video.Groups[1].Value);
        if (ChannelUrl().Match(s) is { Success: true } channel)
            return new YouTubeTarget(YouTubeTargetKind.Channel, channel.Groups[1].Value);
        if (HandleUrl().Match(s) is { Success: true } handle)
            return new YouTubeTarget(YouTubeTargetKind.Handle, handle.Groups[1].Value);
        if (BareId().IsMatch(s))
            return new YouTubeTarget(YouTubeTargetKind.Video, s);
        return null;
    }

    public static string? ChannelIdFromChannels(string json) =>
        FirstItem(json) is { } item ? item.GetProperty("id").GetString() : null;

    public static string? VideoIdFromSearch(string json) =>
        FirstItem(json) is { } item && item.GetProperty("id").TryGetProperty("videoId", out var id) ? id.GetString() : null;

    public static string? LiveChatIdFromVideos(string json) =>
        FirstItem(json) is { } item
        && item.TryGetProperty("liveStreamingDetails", out var live)
        && live.TryGetProperty("activeLiveChatId", out var chat)
            ? chat.GetString()
            : null;

    public static YouTubePage ParseMessages(string json)
    {
        var root = JsonDocument.Parse(json).RootElement;
        var messages = new List<ChatMessage>();
        if (root.TryGetProperty("items", out var items))
        {
            foreach (var item in items.EnumerateArray())
            {
                var snippet = item.GetProperty("snippet");
                if (!snippet.TryGetProperty("displayMessage", out var text) || text.GetString() is not { Length: > 0 } message)
                    continue;
                var author = item.TryGetProperty("authorDetails", out var details) && details.TryGetProperty("displayName", out var name) ? name.GetString() ?? "" : "";
                var time = snippet.TryGetProperty("publishedAt", out var published) && published.TryGetDateTimeOffset(out var at) ? at : DateTimeOffset.UtcNow;
                messages.Add(new ChatMessage(ChatSource.YouTube, author, message, null, time));
            }
        }
        var next = root.TryGetProperty("nextPageToken", out var token) ? token.GetString() : null;
        var poll = root.TryGetProperty("pollingIntervalMillis", out var ms) ? TimeSpan.FromMilliseconds(Math.Max(ms.GetInt32(), 2000)) : TimeSpan.FromSeconds(5);
        return new YouTubePage(messages, next, poll, root.TryGetProperty("offlineAt", out _));
    }

    private static JsonElement? FirstItem(string json)
    {
        var root = JsonDocument.Parse(json).RootElement;
        return root.TryGetProperty("items", out var items) && items.GetArrayLength() > 0 ? items[0] : null;
    }

    [GeneratedRegex(@"(?:[?&]v=|youtu\.be/|/live/|/shorts/)([\w-]{11})")]
    private static partial Regex VideoUrl();

    [GeneratedRegex(@"/channel/(UC[\w-]{22})")]
    private static partial Regex ChannelUrl();

    [GeneratedRegex(@"^(?:https?://(?:www\.|m\.)?youtube\.com/)?(@[\w.\-]{3,30})")]
    private static partial Regex HandleUrl();

    [GeneratedRegex(@"^[\w-]{11}$")]
    private static partial Regex BareId();
}
