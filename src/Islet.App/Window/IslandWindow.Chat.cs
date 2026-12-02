using Islet.App.Services;
using Islet.Core.Island;
using Islet.Core.Settings;
using Islet.Core.Streams;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    // Chat counts as active, keeping the island out, while messages keep arriving.
    private static readonly TimeSpan ChatActiveWindow = TimeSpan.FromMinutes(2);

    private readonly ChatLog _chat = new();
    private readonly Dictionary<ChatSource, ChatStatus> _chatStatus = [];
    private ChatService? _chatService;
    private bool _chatConfigured;

    private string ChatStatusLine => _chatStatus.Count == 0 ? ""
        : string.Join("  ·  ", _chatStatus.OrderBy(s => s.Key).Select(s => _chatStatus.Count > 1 ? $"{s.Key}: {s.Value.Text}" : s.Value.Text));

    private void ApplyChatSettings(AppSettings settings)
    {
        if (Demo)
            return;
        var twitch = settings.StreamChat ? TwitchIrc.NormalizeChannel(settings.TwitchChannel) : null;
        var youtube = settings.StreamChat ? YouTubeChat.ParseTarget(settings.YouTubeChat) : null;
        var configured = twitch is not null || youtube is not null;
        if (configured)
            _chatService ??= new ChatService(message => Post(() => OnChatMessage(message)), (source, status) => Post(() => OnChatStatus(source, status)));
        _chatService?.Apply(twitch, youtube, settings.YouTubeApiKey.Trim());
        if (!configured && _chatConfigured)
            _chat.Clear();
        _chatConfigured = configured;
        UpdateChatActivity();
    }

    private void OnChatMessage(ChatMessage message)
    {
        _chat.Add(message);
        if (_island.Panel == IslandPanel.Chat && _scroll > 0)
            _scroll = Math.Min(_scroll + 1, Math.Max(0, _chat.Count - IslandLayout.ChatRows(CurrentRect)));
        _dirty = true;
        UpdateChatActivity();
    }

    private void OnChatStatus(ChatSource source, ChatStatus? status)
    {
        if (status is null)
            _chatStatus.Remove(source);
        else
            _chatStatus[source] = status;
        _dirty = true;
    }

    // Also called every second from the stats tick, so a quiet chat lets the island tuck away again.
    private void UpdateChatActivity()
    {
        var now = DateTimeOffset.Now;
        var live = _chatConfigured && _chat.Recent(now, ChatActiveWindow) is not null;
        if ((_island.ChatLive && _island.Mode == IslandMode.Compact) || (_island.Mode == IslandMode.Expanded && _island.Panel == IslandPanel.Chat))
            _dirty = true;
        if (_chatConfigured != _island.ChatTab || live != _island.ChatLive)
            Change(() => _island.SetChat(_chatConfigured, live, Now));
    }

    private void ScrollChat(int delta)
    {
        var max = Math.Max(0, _chat.Count - IslandLayout.ChatRows(CurrentRect));
        Change(() => _scroll = Math.Clamp(_scroll + Math.Sign(delta), 0, max));
    }
}
