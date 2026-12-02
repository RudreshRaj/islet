using System.Text.Json.Nodes;

namespace Islet.Core.Agents;

public enum PermissionDecision
{
    // No decision: the agent shows its own permission prompt in the terminal.
    Ask,
    Allow,
    Deny,
}

// Response bodies for a held PermissionRequest hook (https://code.claude.com/docs/en/hooks.md#permissionrequest-decision-control).
public static class PermissionReply
{
    public const string None = "{}";

    public static string Json(PermissionDecision decision) => decision switch
    {
        PermissionDecision.Allow => """{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}""",
        PermissionDecision.Deny => """{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"deny","message":"Denied from Islet"}}}""",
        _ => None,
    };

    // AskUserQuestion only runs on "allow" with updatedInput: the original input plus an answers map.
    public static string Answer(string toolInput, IReadOnlyDictionary<string, string> answers)
    {
        var input = JsonNode.Parse(toolInput)?.AsObject() ?? [];
        var map = new JsonObject();
        foreach (var (question, label) in answers)
            map[question] = label;
        input["answers"] = map;
        var reply = new JsonObject
        {
            ["hookSpecificOutput"] = new JsonObject
            {
                ["hookEventName"] = "PermissionRequest",
                ["decision"] = new JsonObject { ["behavior"] = "allow", ["updatedInput"] = input },
            },
        };
        return reply.ToJsonString();
    }
}
