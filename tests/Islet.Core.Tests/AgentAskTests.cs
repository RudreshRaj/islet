using System.Text.Json;
using Islet.Core.Agents;
using Islet.Core.Island;

namespace Islet.Core.Tests;

public class AgentAskTests
{
    private const string Hook = """
        {"session_id":"s1","hook_event_name":"PermissionRequest","cwd":"C:\\work\\demo","tool_name":"AskUserQuestion",
         "tool_input":{"questions":[
           {"question":"Which framework?","header":"Framework","options":[{"label":"React","description":"Component library"},{"label":"Vue","description":"Progressive framework"}],"multiSelect":false},
           {"question":"Which extras?","header":"Extras","options":[{"label":"Tests"},{"label":"Docs"},{"label":"CI"}],"multiSelect":true}],
           "extra":42}}
        """;

    private static AgentAsk Ask() => AgentSessions.Parse(Hook)!.Ask!;

    [Fact]
    public void Parses_questions_from_an_AskUserQuestion_permission_request()
    {
        var ask = Ask();
        Assert.Equal(2, ask.Questions.Count);
        Assert.Equal("Which framework?", ask.Questions[0].Text);
        Assert.Equal("Framework", ask.Questions[0].Header);
        Assert.Equal(new AgentOption("Vue", "Progressive framework"), ask.Questions[0].Options[1]);
        Assert.False(ask.Questions[0].MultiSelect);
        Assert.True(ask.Questions[1].MultiSelect);
        Assert.Equal("", ask.Questions[1].Options[0].Description);
    }

    [Fact]
    public void Other_tools_and_malformed_input_have_no_questions()
    {
        Assert.Null(AgentSessions.Parse("""{"session_id":"s","hook_event_name":"PermissionRequest","tool_name":"Bash","tool_input":{"command":"ls"}}""")!.Ask);
        Assert.Null(AgentSessions.Parse("""{"session_id":"s","hook_event_name":"PermissionRequest","tool_name":"AskUserQuestion","tool_input":{"questions":[{"question":"Q","options":[]}]}}""")!.Ask);
        Assert.Null(AgentSessions.Parse("""{"session_id":"s","hook_event_name":"PermissionRequest","tool_name":"AskUserQuestion","tool_input":{}}""")!.Ask);
    }

    [Fact]
    public void Single_select_answers_on_click_and_multi_select_waits_for_next()
    {
        var ask = Ask().Choose(1);
        Assert.Single(ask.Answered);
        Assert.True(ask.Current!.MultiSelect);

        ask = ask.Choose(2).Choose(0).Choose(2).Choose(1);
        Assert.Equal([0, 1], ask.Ticked);
        Assert.False(ask.IsComplete);
        ask = ask.Next();
        Assert.True(ask.IsComplete);
        Assert.Null(ask.Current);
        Assert.Same(ask, ask.Choose(0));
    }

    [Fact]
    public void Next_needs_at_least_one_tick_and_out_of_range_options_are_ignored()
    {
        var ask = Ask().Choose(5);
        Assert.Empty(ask.Answered);
        ask = ask.Choose(0);
        Assert.Same(ask, ask.Next());
    }

    [Fact]
    public void Reply_echoes_the_input_and_adds_answers()
    {
        var ask = Ask().Choose(0).Choose(2).Choose(0).Next();
        using var reply = JsonDocument.Parse(ask.Reply());
        var output = reply.RootElement.GetProperty("hookSpecificOutput");
        Assert.Equal("PermissionRequest", output.GetProperty("hookEventName").GetString());
        var decision = output.GetProperty("decision");
        Assert.Equal("allow", decision.GetProperty("behavior").GetString());
        var input = decision.GetProperty("updatedInput");
        Assert.Equal(2, input.GetProperty("questions").GetArrayLength());
        Assert.Equal(42, input.GetProperty("extra").GetInt32());
        var answers = input.GetProperty("answers");
        Assert.Equal("React", answers.GetProperty("Which framework?").GetString());
        Assert.Equal("Tests, CI", answers.GetProperty("Which extras?").GetString());
    }

    [Fact]
    public void Held_question_shows_on_the_session_and_clears_with_the_decision()
    {
        var sessions = new AgentSessions();
        sessions.Apply(AgentSessions.Parse(Hook)! with { Held = true }, DateTimeOffset.UnixEpoch);
        var session = Assert.Single(sessions.Sessions);
        Assert.False(session.CanDecide);
        Assert.NotNull(session.Ask);
        Assert.Equal("Which framework?", session.Detail);
        Assert.Same(session, sessions.Asking);

        Assert.True(sessions.SetAsk("s1", session.Ask!.Choose(0)));
        Assert.Single(sessions.Asking!.Ask!.Answered);
        Assert.True(sessions.ClearDecision("s1"));
        Assert.Null(sessions.Asking);
        Assert.False(sessions.SetAsk("s1", session.Ask));
    }

    [Fact]
    public void Unheld_question_is_not_answerable_in_the_island()
    {
        var sessions = new AgentSessions();
        sessions.Apply(AgentSessions.Parse(Hook)!, DateTimeOffset.UnixEpoch);
        Assert.Null(sessions.Asking);
    }

    [Fact]
    public void Ask_layout_fits_the_agents_panel_and_hit_tests_options()
    {
        var island = IslandLayout.IslandRect(420f, 252f);
        foreach (var count in new[] { 2, 3, 4 })
        {
            for (var i = 0; i < count; i++)
            {
                var r = IslandLayout.AskOption(island, i, count);
                Assert.True(r.Height >= 40f);
                Assert.True(r.Bottom <= IslandLayout.AskButton(island, terminal: true).Y);
                Assert.True(r.Y >= IslandLayout.AskQuestion(island).Bottom);
                Assert.Equal(new IslandHit(HitKind.AskOption, i), IslandLayout.AskHitTest(island, count, false, r.CenterX, r.CenterY));
            }
        }
        Assert.Equal(island.Width - 36f, IslandLayout.AskOption(island, 2, 3).Width, 3);
        var terminal = IslandLayout.AskButton(island, terminal: true);
        var next = IslandLayout.AskButton(island, terminal: false);
        Assert.Equal(new IslandHit(HitKind.AskTerminal), IslandLayout.AskHitTest(island, 2, false, terminal.CenterX, terminal.CenterY));
        Assert.Null(IslandLayout.AskHitTest(island, 2, false, next.CenterX, next.CenterY));
        Assert.Equal(new IslandHit(HitKind.AskNext), IslandLayout.AskHitTest(island, 2, true, next.CenterX, next.CenterY));
        Assert.True(terminal.Bottom <= island.Bottom);
    }

    [Fact]
    public void Shelf_menu_buttons_sit_inside_their_tile()
    {
        var island = IslandLayout.IslandRect(420f, 236f);
        var tile = IslandLayout.ShelfTile(island, 3);
        var share = IslandLayout.ShelfMenuButton(tile, remove: false);
        var remove = IslandLayout.ShelfMenuButton(tile, remove: true);
        Assert.True(share.Bottom < remove.Y);
        Assert.True(remove.Bottom <= tile.Bottom);
        Assert.True(share.X >= tile.X && share.Right <= tile.Right);
        Assert.Equal(new IslandHit(HitKind.ShelfShare, 3), IslandLayout.ShelfMenuHitTest(island, 3, share.CenterX, share.CenterY));
        Assert.Equal(new IslandHit(HitKind.ShelfRemove, 3), IslandLayout.ShelfMenuHitTest(island, 3, remove.CenterX, remove.CenterY));
        Assert.Null(IslandLayout.ShelfMenuHitTest(island, 3, tile.X + 1f, tile.Bottom - 1f));
    }
}
