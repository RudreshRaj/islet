using Islet.App.Services;
using Islet.Core.Agents;
using Islet.Core.Audio;
using Islet.Core.Island;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    private readonly Islet.Core.Agents.AgentSessions _agents = new();
    private AgentHookServer? _agentServer;

    private void ApplyAgentSettings(bool enabled)
    {
        if (Demo)
            return;
        if (enabled && _agentServer is null)
        {
            _agentServer = new AgentHookServer(e => Post(() => OnAgentEvent(e)), id => Post(() =>
            {
                if (_agents.ClearDecision(id))
                    _dirty = true;
            }));
            _agentServer.Start();
        }
        else if (!enabled && _agentServer is not null)
        {
            _agentServer.Dispose();
            _agentServer = null;
            foreach (var session in _agents.Sessions)
                _agents.Apply(new Islet.Core.Agents.AgentEvent(session.Id, "SessionEnd", null, null, null, null), DateTimeOffset.Now);
            AgentsChanged();
        }
    }

    private void OnAgentEvent(Islet.Core.Agents.AgentEvent e)
    {
        var alert = _agents.Apply(e, DateTimeOffset.Now);
        AgentsChanged();
        if (e.Held && _island.Mode != IslandMode.Expanded && _agents.Sessions.FirstOrDefault(s => s.Id == e.SessionId) is { } waiting)
        {
            // The agent is blocked on this answer: put Allow / Deny one hover away.
            Change(() =>
            {
                _island.ShowPanel(IslandPanel.Agents, Now);
                _island.ShowHud(HudState.Agent(waiting.Project, Loc.F(Strings.Agents_HoverToAnswer, waiting.Detail), needsInput: true), Now, TimeSpan.FromSeconds(8));
            });
            return;
        }
        if (alert is { } a && _island.Mode != IslandMode.Expanded)
        {
            var needsInput = a.Kind == Islet.Core.Agents.AgentAlertKind.NeedsInput;
            if (!needsInput)
                OwnToast.Show(Loc.F(Strings.Agents_DoneToast, a.Project), a.Detail);
            Change(() => _island.ShowHud(HudState.Agent(a.Project, a.Detail, needsInput), Now, TimeSpan.FromSeconds(needsInput ? 6 : 3)));
        }
    }

    private void Decide(AgentSession session, PermissionDecision decision)
    {
        _agentServer?.Resolve(session.Id, PermissionReply.Json(decision));
        if (_agents.ClearDecision(session.Id))
            _dirty = true;
    }

    // Each option click moves to the next question; the last answer goes back to the agent.
    private void AnswerAsk(Func<AgentAsk, AgentAsk> step)
    {
        if (_agents.Asking is not { Ask: { } ask } session)
            return;
        var next = step(ask);
        if (next.IsComplete)
        {
            _agentServer?.Resolve(session.Id, next.Reply());
            _agents.ClearDecision(session.Id);
        }
        else
        {
            _agents.SetAsk(session.Id, next);
        }
        _dirty = true;
    }

    private void AgentsChanged() => Change(() => _island.SetAgentActive(_agents.AnyWorking, Now));
}
