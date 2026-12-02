using Islet.Core.Agents;

namespace Islet.Core.Tests;

public class AgentSessionsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private static AgentEvent Event(string name, string id = "s1", string? tool = null, string? target = null, string? message = null) =>
        new(id, name, @"C:\work\islet", tool, target, message);

    [Fact]
    public void ParsesHookJson()
    {
        var e = AgentSessions.Parse("""
            {"session_id":"abc","hook_event_name":"PreToolUse","cwd":"C:\\work\\app","tool_name":"Edit","tool_input":{"file_path":"C:\\work\\app\\src\\main.cs"}}
            """);
        Assert.Equal(new AgentEvent("abc", "PreToolUse", @"C:\work\app", "Edit", @"C:\work\app\src\main.cs", null), e);
        Assert.Null(AgentSessions.Parse("not json"));
        Assert.Null(AgentSessions.Parse("""{"hook_event_name":"Stop"}"""));
    }

    [Fact]
    public void TracksStateAndDescribesTools()
    {
        var sessions = new AgentSessions();
        sessions.Apply(Event("SessionStart"), T0);
        sessions.Apply(Event("UserPromptSubmit"), T0);
        sessions.Apply(Event("PreToolUse", tool: "Edit", target: @"C:\work\islet\a.cs"), T0);

        var s = Assert.Single(sessions.Sessions);
        Assert.Equal("islet", s.Project);
        Assert.Equal(AgentState.Working, s.State);
        Assert.Equal("Editing a.cs", s.Detail);
        Assert.True(sessions.AnyWorking);
    }

    [Fact]
    public void AlertsWhenInputIsNeededAndWhenWorkFinishes()
    {
        var sessions = new AgentSessions();
        sessions.Apply(Event("UserPromptSubmit"), T0);
        var waiting = sessions.Apply(Event("Notification", message: "Permission needed"), T0);
        Assert.Equal(new AgentAlert(AgentAlertKind.NeedsInput, "islet", "Permission needed"), waiting);

        sessions.Apply(Event("UserPromptSubmit"), T0);
        Assert.Equal(AgentAlertKind.Finished, sessions.Apply(Event("Stop"), T0)?.Kind);
        Assert.Null(sessions.Apply(Event("Stop"), T0));
    }

    [Fact]
    public void WaitingSessionsSortFirstAndOldOnesExpire()
    {
        var sessions = new AgentSessions();
        sessions.Apply(Event("UserPromptSubmit", id: "a"), T0);
        sessions.Apply(Event("Notification", id: "b"), T0);
        Assert.Equal("b", sessions.Sessions[0].Id);

        sessions.Apply(Event("Stop", id: "a"), T0);
        Assert.True(sessions.Expire(T0 + TimeSpan.FromMinutes(20)));
        Assert.Equal(AgentState.Idle, sessions.Sessions.Single(s => s.Id == "a").State);

        Assert.True(sessions.Expire(T0 + TimeSpan.FromHours(4)));
        Assert.Empty(sessions.Sessions);
    }

    [Fact]
    public void SessionEndRemovesTheSession()
    {
        var sessions = new AgentSessions();
        sessions.Apply(Event("SessionStart"), T0);
        sessions.Apply(Event("SessionEnd"), T0);
        Assert.Empty(sessions.Sessions);
    }

    [Fact]
    public void PermissionRequestsNeedInput()
    {
        var sessions = new AgentSessions();
        sessions.Apply(Event("UserPromptSubmit"), T0);
        var alert = sessions.Apply(Event("PermissionRequest", tool: "Bash"), T0);
        Assert.Equal(new AgentAlert(AgentAlertKind.NeedsInput, "islet", "Asks to use Bash"), alert);
    }

    [Fact]
    public void HeldPermissionRequestsCanBeDecidedUntilTheNextEvent()
    {
        var sessions = new AgentSessions();
        sessions.Apply(Event("UserPromptSubmit"), T0);
        sessions.Apply(Event("PermissionRequest", tool: "Bash") with { Held = true }, T0);
        Assert.True(sessions.Sessions[0].CanDecide);
        Assert.True(sessions.ClearDecision("s1"));
        Assert.False(sessions.ClearDecision("s1"));
        sessions.Apply(Event("PermissionRequest", tool: "Bash") with { Held = true }, T0);
        sessions.Apply(Event("PostToolUse", tool: "Bash"), T0);
        Assert.False(sessions.Sessions[0].CanDecide);
    }

    [Fact]
    public void PermissionRepliesUseTheHookSchema()
    {
        Assert.Equal("{}", PermissionReply.Json(PermissionDecision.Ask));
        using var allow = System.Text.Json.JsonDocument.Parse(PermissionReply.Json(PermissionDecision.Allow));
        var output = allow.RootElement.GetProperty("hookSpecificOutput");
        Assert.Equal("PermissionRequest", output.GetProperty("hookEventName").GetString());
        Assert.Equal("allow", output.GetProperty("decision").GetProperty("behavior").GetString());
        using var deny = System.Text.Json.JsonDocument.Parse(PermissionReply.Json(PermissionDecision.Deny));
        Assert.Equal("deny", deny.RootElement.GetProperty("hookSpecificOutput").GetProperty("decision").GetProperty("behavior").GetString());
    }
}
