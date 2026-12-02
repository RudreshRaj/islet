using System.Text.Json;

namespace Islet.Core.Agents;

public sealed record AgentOption(string Label, string Description);

public sealed record AgentQuestion(string Text, string Header, IReadOnlyList<AgentOption> Options, bool MultiSelect);

// A held AskUserQuestion call: the questions, the answers picked so far in the island, and the original tool input,
// which the reply has to echo back with an "answers" object added.
public sealed record AgentAsk(string ToolInput, IReadOnlyList<AgentQuestion> Questions)
{
    public IReadOnlyList<IReadOnlyList<int>> Answered { get; init; } = [];

    // Options ticked on the current multi-select question, not yet confirmed with Next.
    public IReadOnlyList<int> Ticked { get; init; } = [];

    public bool IsComplete => Answered.Count >= Questions.Count;

    public AgentQuestion? Current => IsComplete ? null : Questions[Answered.Count];

    public AgentAsk Choose(int option)
    {
        if (Current is not { } question || (uint)option >= (uint)question.Options.Count)
            return this;
        if (!question.MultiSelect)
            return this with { Answered = [.. Answered, [option]], Ticked = [] };
        return this with { Ticked = Ticked.Contains(option) ? [.. Ticked.Where(i => i != option)] : [.. Ticked, option] };
    }

    public AgentAsk Next() =>
        Current is { MultiSelect: true } && Ticked.Count > 0
            ? this with { Answered = [.. Answered, [.. Ticked.Order()]], Ticked = [] }
            : this;

    // Question text -> chosen label; multi-select labels are joined with commas, as the hooks reference describes.
    public IReadOnlyDictionary<string, string> Answers()
    {
        var answers = new Dictionary<string, string>();
        for (var i = 0; i < Math.Min(Answered.Count, Questions.Count); i++)
        {
            var question = Questions[i];
            answers[question.Text] = string.Join(", ", Answered[i].Select(o => question.Options[o].Label));
        }
        return answers;
    }

    public string Reply() => PermissionReply.Answer(ToolInput, Answers());

    public static AgentAsk? Parse(JsonElement toolInput)
    {
        if (toolInput.ValueKind != JsonValueKind.Object || !toolInput.TryGetProperty("questions", out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        var questions = new List<AgentQuestion>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || Text(item, "question") is not { Length: > 0 } text)
                return null;
            var options = new List<AgentOption>();
            if (item.TryGetProperty("options", out var opts) && opts.ValueKind == JsonValueKind.Array)
            {
                foreach (var option in opts.EnumerateArray())
                {
                    if (option.ValueKind == JsonValueKind.Object && Text(option, "label") is { Length: > 0 } label)
                        options.Add(new AgentOption(label, Text(option, "description") ?? ""));
                }
            }
            if (options.Count == 0)
                return null;
            var multi = item.TryGetProperty("multiSelect", out var m) && m.ValueKind == JsonValueKind.True;
            questions.Add(new AgentQuestion(text, Text(item, "header") ?? "", options, multi));
        }
        return questions.Count == 0 ? null : new AgentAsk(toolInput.GetRawText(), questions);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
