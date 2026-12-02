namespace Islet.Core.Streams;

public enum ChatSource
{
    Twitch,
    YouTube,
}

// Color is "#RRGGBB" when the platform gives the author one.
public sealed record ChatMessage(ChatSource Source, string Author, string Text, string? Color, DateTimeOffset Time);

// The last messages across every connected chat, oldest first.
public sealed class ChatLog(int capacity = 200)
{
    private readonly Queue<ChatMessage> _messages = new();

    public IReadOnlyList<ChatMessage> Messages => [.. _messages];

    public int Count => _messages.Count;

    public ChatMessage? Latest { get; private set; }

    public void Add(ChatMessage message)
    {
        _messages.Enqueue(message);
        while (_messages.Count > capacity)
            _messages.Dequeue();
        Latest = message;
    }

    public void Clear()
    {
        _messages.Clear();
        Latest = null;
    }

    // Fresh enough to show in the compact island as a ticker.
    public ChatMessage? Recent(DateTimeOffset now, TimeSpan window) =>
        Latest is { } latest && now - latest.Time <= window ? latest : null;
}
