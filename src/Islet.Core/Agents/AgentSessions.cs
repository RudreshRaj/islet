using System.Text.Json;

namespace Islet.Core.Agents;

public enum AgentState
{
    Idle,
    Working,
    Waiting,
    Done,
}

// One hook call from a coding agent: the JSON it writes to the hook command's stdin.
public sealed record AgentEvent(string SessionId, string Name, string? Folder, string? Tool, string? Target, string? Message)
{
    // Set when the hook server is holding a PermissionRequest open, so the island can answer it.
    public bool Held { get; init; }

    // The questions of an AskUserQuestion call, when this is its PermissionRequest.
    public AgentAsk? Ask { get; init; }
}

public sealed record AgentSession(string Id, string Project, string? Folder, AgentState State, string Detail, DateTimeOffset Updated, bool CanDecide = false, AgentAsk? Ask = null);

public enum AgentAlertKind
{
    NeedsInput,
    Finished,
}

public readonly record struct AgentAlert(AgentAlertKind Kind, string Project, string Detail);

public sealed class AgentSessions
{
    public static readonly TimeSpan Forget = TimeSpan.FromHours(3);
    public static readonly TimeSpan DoneFades = TimeSpan.FromMinutes(15);

    private readonly Dictionary<string, AgentSession> _sessions = [];

    private static string Ready => UiText.Get("Agent_Ready", "Ready");
    private static string Working => UiText.Get("Agent_Working", "Working");

    // Needing input first, then working, then the rest, newest first within each.
    public IReadOnlyList<AgentSession> Sessions => [.. _sessions.Values
        .OrderBy(s => s.State switch { AgentState.Waiting => 0, AgentState.Working => 1, AgentState.Done => 2, _ => 3 })
        .ThenByDescending(s => s.Updated)];

    public bool AnyWorking => _sessions.Values.Any(s => s.State == AgentState.Working);

    public AgentSession? Busiest => Sessions.FirstOrDefault(s => s.State is AgentState.Working or AgentState.Waiting);

    public AgentAlert? Apply(AgentEvent e, DateTimeOffset now)
    {
        if (e.Name == "SessionEnd")
        {
            _sessions.Remove(e.SessionId);
            return null;
        }

        _sessions.TryGetValue(e.SessionId, out var current);
        var folder = e.Folder ?? current?.Folder;
        var project = ProjectName(folder) ?? current?.Project ?? UiText.Get("Agent_Name", "Agent");
        var (state, detail) = e.Name switch
        {
            "SessionStart" => (AgentState.Idle, Ready),
            "UserPromptSubmit" => (AgentState.Working, UiText.Get("Agent_Thinking", "Thinking")),
            "PreToolUse" => (AgentState.Working, Describe(e.Tool, e.Target)),
            "PostToolUse" => (AgentState.Working, current?.Detail ?? Working),
            "Notification" => (AgentState.Waiting, string.IsNullOrWhiteSpace(e.Message) ? UiText.Get("Agent_NeedsInput", "Needs your input") : e.Message.Trim()),
            "PermissionRequest" when e.Ask is { } ask => (AgentState.Waiting, ask.Questions[0].Text),
            "PermissionRequest" => (AgentState.Waiting, e.Tool is { Length: > 0 } tool ? UiText.Format("Agent_AsksToUse", "Asks to use {0}", tool) : UiText.Get("Agent_AsksPermission", "Asks for permission")),
            "Elicitation" => (AgentState.Waiting, string.IsNullOrWhiteSpace(e.Message) ? UiText.Get("Agent_HasQuestion", "Has a question") : e.Message.Trim()),
            "PermissionDenied" or "ElicitationResult" or "PostToolUseFailure" => (AgentState.Working, current?.Detail ?? Working),
            "Stop" => (AgentState.Done, UiText.Get("Agent_Finished", "Finished")),
            "StopFailure" => (AgentState.Done, UiText.Get("Agent_StoppedWithError", "Stopped with an error")),
            _ => (current?.State ?? AgentState.Idle, current?.Detail ?? Ready),
        };
        var held = e.Held && e.Name == "PermissionRequest";
        _sessions[e.SessionId] = new AgentSession(e.SessionId, project, folder, state, detail, now, held && e.Ask is null, held ? e.Ask : null);

        if (state == current?.State)
            return null;
        return state switch
        {
            AgentState.Waiting => new AgentAlert(AgentAlertKind.NeedsInput, project, detail),
            AgentState.Done when current?.State == AgentState.Working => new AgentAlert(AgentAlertKind.Finished, project, detail),
            _ => null,
        };
    }

    public bool ClearDecision(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var session) || !(session.CanDecide || session.Ask is not null))
            return false;
        _sessions[sessionId] = session with { CanDecide = false, Ask = null };
        return true;
    }

    // Progress on a held question (options picked so far).
    public bool SetAsk(string sessionId, AgentAsk ask)
    {
        if (!_sessions.TryGetValue(sessionId, out var session) || session.Ask is null)
            return false;
        _sessions[sessionId] = session with { Ask = ask };
        return true;
    }

    // The first session whose question is waiting on the island.
    public AgentSession? Asking => Sessions.FirstOrDefault(s => s.Ask is not null);

    public bool Expire(DateTimeOffset now)
    {
        var changed = false;
        foreach (var session in _sessions.Values.ToList())
        {
            if (now - session.Updated > Forget)
            {
                _sessions.Remove(session.Id);
                changed = true;
            }
            else if (session.State == AgentState.Done && now - session.Updated > DoneFades)
            {
                _sessions[session.Id] = session with { State = AgentState.Idle, Detail = Ready };
                changed = true;
            }
        }
        return changed;
    }

    public static string Describe(string? tool, string? target)
    {
        var file = string.IsNullOrEmpty(target) ? null : Path.GetFileName(target);
        return tool switch
        {
            "Edit" or "MultiEdit" or "Write" or "NotebookEdit" => file is null ? UiText.Get("Agent_Editing", "Editing") : UiText.Format("Agent_EditingFile", "Editing {0}", file),
            "Read" => file is null ? UiText.Get("Agent_Reading", "Reading") : UiText.Format("Agent_ReadingFile", "Reading {0}", file),
            "Bash" or "PowerShell" => UiText.Get("Agent_RunningCommand", "Running a command"),
            "Grep" or "Glob" => UiText.Get("Agent_Searching", "Searching"),
            "WebFetch" or "WebSearch" => UiText.Get("Agent_Browsing", "Browsing"),
            "Task" or "Agent" => UiText.Get("Agent_RunningSubagent", "Running a subagent"),
            "TodoWrite" => UiText.Get("Agent_Planning", "Planning"),
            "AskUserQuestion" => UiText.Get("Agent_Asking", "Asking you a question"),
            null or "" => Working,
            _ => tool,
        };
    }

    public static string? ProjectName(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
            return null;
        var name = Path.GetFileName(folder.TrimEnd('\\', '/'));
        return string.IsNullOrEmpty(name) ? folder : name;
    }

    public static AgentEvent? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "session_id") is not { } id || Text(root, "hook_event_name") is not { } name)
                return null;
            string? target = null;
            AgentAsk? ask = null;
            var tool = Text(root, "tool_name");
            if (root.TryGetProperty("tool_input", out var input) && input.ValueKind == JsonValueKind.Object)
            {
                target = Text(input, "file_path") ?? Text(input, "notebook_path") ?? Text(input, "path");
                if (tool == "AskUserQuestion")
                    ask = AgentAsk.Parse(input);
            }
            return new AgentEvent(id, name, Text(root, "cwd"), tool, target, Text(root, "message")) { Ask = ask };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
