namespace Islet.Core.Streams;

public enum TwitchLineKind
{
    Other,
    Ping,
    Message,
    Joined,
    Reconnect,
}

public readonly record struct TwitchLine(TwitchLineKind Kind, ChatMessage? Message = null, string? Payload = null);

// Anonymous read-only Twitch chat over IRC (WebSocket). Lines look like:
// @color=#1E90FF;display-name=Name;... :name!name@name.tmi.twitch.tv PRIVMSG #channel :hello
public static class TwitchIrc
{
    public const string Url = "wss://irc-ws.chat.twitch.tv:443";

    public static IReadOnlyList<string> Handshake(string channel, int nickSuffix) =>
    [
        "CAP REQ :twitch.tv/tags",
        "PASS SCHMOOPIIE",
        $"NICK justinfan{nickSuffix}",
        $"JOIN #{channel}",
    ];

    // Accepts "name", "#name" or a twitch.tv URL; null when it can't be a channel login.
    public static string? NormalizeChannel(string input)
    {
        var s = input.Trim();
        var at = s.IndexOf("twitch.tv/", StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
            s = s[(at + "twitch.tv/".Length)..].Split('/', '?', '#')[0];
        s = s.TrimStart('#').ToLowerInvariant();
        return s.Length is >= 3 and <= 25 && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? s : null;
    }

    public static TwitchLine Parse(string line, DateTimeOffset now)
    {
        var rest = line.TrimEnd('\r', '\n');
        if (rest.StartsWith("PING", StringComparison.Ordinal))
            return new TwitchLine(TwitchLineKind.Ping, Payload: rest.Length > 5 ? rest[5..] : ":tmi.twitch.tv");

        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        if (rest.StartsWith('@'))
        {
            var end = rest.IndexOf(' ', StringComparison.Ordinal);
            if (end < 0)
                return default;
            foreach (var pair in rest[1..end].Split(';'))
            {
                var eq = pair.IndexOf('=', StringComparison.Ordinal);
                if (eq > 0)
                    tags[pair[..eq]] = Unescape(pair[(eq + 1)..]);
            }
            rest = rest[(end + 1)..];
        }

        var prefix = "";
        if (rest.StartsWith(':'))
        {
            var end = rest.IndexOf(' ', StringComparison.Ordinal);
            if (end < 0)
                return default;
            prefix = rest[1..end];
            rest = rest[(end + 1)..];
        }

        var space = rest.IndexOf(' ', StringComparison.Ordinal);
        var command = space < 0 ? rest : rest[..space];
        switch (command)
        {
            case "RECONNECT":
                return new TwitchLine(TwitchLineKind.Reconnect);
            case "366":
                return new TwitchLine(TwitchLineKind.Joined);
            case "PRIVMSG":
                {
                    var colon = rest.IndexOf(" :", StringComparison.Ordinal);
                    if (colon < 0)
                        return default;
                    var text = rest[(colon + 2)..];
                    if (text.StartsWith("\u0001ACTION ", StringComparison.Ordinal))
                        text = text[8..].TrimEnd('\u0001');
                    var login = prefix.Split('!')[0];
                    var author = tags.TryGetValue("display-name", out var display) && display.Length > 0 ? display : login;
                    var color = tags.TryGetValue("color", out var c) && c.Length == 7 && c[0] == '#' ? c : null;
                    return new TwitchLine(TwitchLineKind.Message, new ChatMessage(ChatSource.Twitch, author, text, color, now));
                }
            default:
                return default;
        }
    }

    private static string Unescape(string value) =>
        value.Contains('\\', StringComparison.Ordinal)
            ? value.Replace(@"\s", " ", StringComparison.Ordinal).Replace(@"\:", ";", StringComparison.Ordinal).Replace(@"\\", @"\", StringComparison.Ordinal)
            : value;
}
