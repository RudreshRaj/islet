using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Islet.Core.Agents;

namespace Islet.App.Services;

// Coding agents report each event (session start, prompt, tool use, waiting, stop) as JSON, either through an
// "http" hook that POSTs it directly or a command hook that pipes it into curl. A tiny HTTP receiver on the
// loopback address takes both; a raw socket is used because HttpListener needs a URL reservation for 127.0.0.1.
// A PermissionRequest posted to a URL with ?hold=<seconds> is kept open until the island answers it (Allow / Deny,
// or the options of an AskUserQuestion) or the time runs out; then the reply is empty and the agent asks in the terminal as usual.
internal sealed class AgentHookServer(Action<AgentEvent> onEvent, Action<string> onReleased) : IDisposable
{
    public const int Port = 47823;
    public const string HookUrl = "http://127.0.0.1:47823/event";
    public const int SuggestedHold = 110;
    private const int MaxHold = 590;

    private const int MaxBody = 1_000_000;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<string>> _pending = new();
    private TcpListener? _listener;

    public bool Running => _listener is not null;

    public void Start()
    {
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, Port);
            _listener.Start();
            _ = Task.Run(AcceptLoop);
        }
        catch (SocketException e)
        {
            _listener = null;
            CrashLog.Write("agent-hooks", e.Message);
        }
    }

    // reply is the JSON body for the hook: PermissionReply.Json(decision) or AgentAsk.Reply().
    public bool Resolve(string sessionId, string reply) =>
        _pending.TryRemove(sessionId, out var pending) && pending.TrySetResult(reply);

    public void Dispose()
    {
        _stop.Cancel();
        foreach (var pending in _pending.Values)
            pending.TrySetResult(PermissionReply.None);
        _listener?.Stop();
        _listener = null;
    }

    private async Task AcceptLoop()
    {
        while (!_stop.IsCancellationRequested && _listener is { } listener)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
            {
                return;
            }
            _ = Task.Run(() => Handle(client));
        }
    }

    private async Task Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 3000;
                var stream = client.GetStream();
                var (method, path, hold, body) = await ReadRequest(stream);
                var status = "404 Not Found";
                var json = "{}";
                if (method == "POST" && path is "/event" or "/agent")
                {
                    status = "400 Bad Request";
                    if (body is not null && AgentSessions.Parse(body) is { } e)
                    {
                        status = "200 OK";
                        json = await Decide(e, hold);
                    }
                }
                var content = Encoding.UTF8.GetBytes(json);
                var reply = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {content.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(reply);
                await stream.WriteAsync(content);
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or FormatException)
            {
                // The hook gave up or sent something that is not HTTP; nothing to answer.
            }
        }
    }

    private async Task<string> Decide(AgentEvent e, int hold)
    {
        // Any other event from the session means the request was answered some other way.
        if (_pending.TryRemove(e.SessionId, out var stale))
            stale.TrySetResult(PermissionReply.None);
        if (e.Name != "PermissionRequest" || hold <= 0)
        {
            onEvent(e);
            return PermissionReply.None;
        }

        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[e.SessionId] = pending;
        onEvent(e with { Held = true });
        try
        {
            return await pending.Task.WaitAsync(TimeSpan.FromSeconds(Math.Min(hold, MaxHold)), _stop.Token);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            _pending.TryRemove(new KeyValuePair<string, TaskCompletionSource<string>>(e.SessionId, pending));
            onReleased(e.SessionId);
            return PermissionReply.None;
        }
    }

    private static async Task<(string? Method, string? Path, int Hold, string? Body)> ReadRequest(NetworkStream stream)
    {
        var buffer = new byte[8192];
        var data = new MemoryStream();
        var headerEnd = -1;
        while (headerEnd < 0)
        {
            var read = await stream.ReadAsync(buffer);
            if (read == 0 || data.Length > 64 * 1024)
                return default;
            data.Write(buffer, 0, read);
            headerEnd = IndexOf(data.GetBuffer(), (int)data.Length, "\r\n\r\n"u8);
        }

        var header = Encoding.ASCII.GetString(data.GetBuffer(), 0, headerEnd);
        var lines = header.Split("\r\n");
        var start = lines[0].Split(' ');
        if (start.Length < 2)
            return default;
        var target = start[1].Split('?', 2);
        var path = target[0];
        var hold = 0;
        if (target.Length > 1)
        {
            foreach (var pair in target[1].Split('&'))
            {
                if (pair.StartsWith("hold=", StringComparison.Ordinal))
                    _ = int.TryParse(pair[5..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out hold);
            }
        }
        var length = 0;
        foreach (var line in lines.Skip(1))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                length = int.Parse(line["Content-Length:".Length..].Trim(), System.Globalization.CultureInfo.InvariantCulture);
        }
        if (length > MaxBody)
            return (start[0], path, hold, null);

        var bodyStart = headerEnd + 4;
        while (data.Length - bodyStart < length)
        {
            var read = await stream.ReadAsync(buffer);
            if (read == 0)
                break;
            data.Write(buffer, 0, read);
        }
        var available = (int)Math.Min(length, data.Length - bodyStart);
        return (start[0], path, hold, Encoding.UTF8.GetString(data.GetBuffer(), bodyStart, available));
    }

    private static int IndexOf(byte[] haystack, int count, ReadOnlySpan<byte> needle) =>
        haystack.AsSpan(0, count).IndexOf(needle);
}
