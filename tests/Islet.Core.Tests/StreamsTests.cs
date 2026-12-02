using Islet.Core.Island;
using Islet.Core.Streams;

namespace Islet.Core.Tests;

public class StreamsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Twitch_message_uses_display_name_and_color()
    {
        var line = TwitchIrc.Parse(@"@badge-info=;color=#1E90FF;display-name=Cool\sGuy;emotes=;id=abc :coolguy!coolguy@coolguy.tmi.twitch.tv PRIVMSG #somechannel :hello there :)" + "\r\n", Now);
        Assert.Equal(TwitchLineKind.Message, line.Kind);
        Assert.Equal(new ChatMessage(ChatSource.Twitch, "Cool Guy", "hello there :)", "#1E90FF", Now), line.Message);
    }

    [Fact]
    public void Twitch_message_without_tags_falls_back_to_login()
    {
        var line = TwitchIrc.Parse(":viewer!viewer@viewer.tmi.twitch.tv PRIVMSG #chan :\u0001ACTION waves\u0001", Now);
        Assert.Equal("viewer", line.Message!.Author);
        Assert.Equal("waves", line.Message.Text);
        Assert.Null(line.Message.Color);
    }

    [Fact]
    public void Twitch_control_lines()
    {
        Assert.Equal(new TwitchLine(TwitchLineKind.Ping, Payload: ":tmi.twitch.tv"), TwitchIrc.Parse("PING :tmi.twitch.tv", Now));
        Assert.Equal(TwitchLineKind.Joined, TwitchIrc.Parse(":justinfan1.tmi.twitch.tv 366 justinfan1 #chan :End of /NAMES list", Now).Kind);
        Assert.Equal(TwitchLineKind.Reconnect, TwitchIrc.Parse(":tmi.twitch.tv RECONNECT", Now).Kind);
        Assert.Equal(TwitchLineKind.Other, TwitchIrc.Parse(":tmi.twitch.tv 001 justinfan1 :Welcome, GLHF!", Now).Kind);
        Assert.Equal(TwitchLineKind.Other, TwitchIrc.Parse("@broken", Now).Kind);
    }

    [Theory]
    [InlineData("SomeChannel", "somechannel")]
    [InlineData("#some_channel", "some_channel")]
    [InlineData("https://www.twitch.tv/SomeChannel/videos?x=1", "somechannel")]
    [InlineData("ab", null)]
    [InlineData("not a channel", null)]
    public void Twitch_channel_is_normalized(string input, string? expected) =>
        Assert.Equal(expected, TwitchIrc.NormalizeChannel(input));

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=jfKfPfyJRdk&t=3", YouTubeTargetKind.Video, "jfKfPfyJRdk")]
    [InlineData("https://youtu.be/jfKfPfyJRdk", YouTubeTargetKind.Video, "jfKfPfyJRdk")]
    [InlineData("https://www.youtube.com/live/jfKfPfyJRdk?si=x", YouTubeTargetKind.Video, "jfKfPfyJRdk")]
    [InlineData("jfKfPfyJRdk", YouTubeTargetKind.Video, "jfKfPfyJRdk")]
    [InlineData("@LofiGirl", YouTubeTargetKind.Handle, "@LofiGirl")]
    [InlineData("https://www.youtube.com/@LofiGirl/live", YouTubeTargetKind.Handle, "@LofiGirl")]
    [InlineData("https://www.youtube.com/channel/UCSJ4gkVC6NrvII8umztf0Ow", YouTubeTargetKind.Channel, "UCSJ4gkVC6NrvII8umztf0Ow")]
    public void YouTube_target_is_recognised(string input, YouTubeTargetKind kind, string value) =>
        Assert.Equal(new YouTubeTarget(kind, value), YouTubeChat.ParseTarget(input));

    [Fact]
    public void YouTube_rejects_other_text()
    {
        Assert.Null(YouTubeChat.ParseTarget(""));
        Assert.Null(YouTubeChat.ParseTarget("lofi girl"));
    }

    [Fact]
    public void YouTube_api_responses_are_read()
    {
        Assert.Equal("UCabc", YouTubeChat.ChannelIdFromChannels("""{"items":[{"id":"UCabc"}]}"""));
        Assert.Null(YouTubeChat.ChannelIdFromChannels("""{"items":[]}"""));
        Assert.Equal("vid12345678", YouTubeChat.VideoIdFromSearch("""{"items":[{"id":{"kind":"youtube#video","videoId":"vid12345678"}}]}"""));
        Assert.Equal("Cg0KC2NoYXQ", YouTubeChat.LiveChatIdFromVideos("""{"items":[{"liveStreamingDetails":{"activeLiveChatId":"Cg0KC2NoYXQ"}}]}"""));
        Assert.Null(YouTubeChat.LiveChatIdFromVideos("""{"items":[{"liveStreamingDetails":{"actualEndTime":"2026-01-01T00:00:00Z"}}]}"""));

        var page = YouTubeChat.ParseMessages("""
            {"nextPageToken":"next","pollingIntervalMillis":800,"items":[
              {"snippet":{"type":"textMessageEvent","publishedAt":"2026-11-30T12:00:00Z","displayMessage":"hi all"},"authorDetails":{"displayName":"Ann"}},
              {"snippet":{"type":"tombstone","publishedAt":"2026-11-30T12:00:01Z"},"authorDetails":{"displayName":"Bob"}}]}
            """);
        Assert.Equal([new ChatMessage(ChatSource.YouTube, "Ann", "hi all", null, Now)], page.Messages);
        Assert.Equal("next", page.NextPageToken);
        Assert.Equal(TimeSpan.FromSeconds(2), page.PollAfter);
        Assert.False(page.Ended);
        Assert.True(YouTubeChat.ParseMessages("""{"offlineAt":"2026-11-30T13:00:00Z","items":[]}""").Ended);
    }

    [Fact]
    public void Chat_log_keeps_the_newest_messages()
    {
        var log = new ChatLog(capacity: 3);
        for (var i = 0; i < 5; i++)
            log.Add(new ChatMessage(ChatSource.Twitch, "a", $"m{i}", null, Now.AddSeconds(i)));
        Assert.Equal(["m2", "m3", "m4"], log.Messages.Select(m => m.Text));
        Assert.Equal("m4", log.Recent(Now.AddSeconds(10), TimeSpan.FromSeconds(30))!.Text);
        Assert.Null(log.Recent(Now.AddMinutes(5), TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void Chat_tab_fits_in_the_row_of_ten()
    {
        var island = IslandLayout.IslandRect(420f, IslandLayout.For(IslandMode.Expanded, IslandPanel.Chat).Height);
        var tabs = IslandLayout.Tabs(chat: true);
        Assert.Equal(11, tabs.Count);
        Assert.Equal(IslandLayout.Tab(island, IslandPanel.Media).X, IslandLayout.Tab(island, IslandPanel.Media, chat: true).X, 1);
        Assert.Equal(IslandLayout.Tab(island, IslandPanel.Call).Right, IslandLayout.Tab(island, IslandPanel.Call, chat: true).Right, 1);
        for (var i = 1; i < tabs.Count; i++)
            Assert.True(IslandLayout.Tab(island, tabs[i], true).X >= IslandLayout.Tab(island, tabs[i - 1], true).Right);
        foreach (var tab in tabs)
        {
            var r = IslandLayout.Tab(island, tab, true);
            Assert.Equal(new IslandHit(HitKind.Tab, Panel: tab), IslandLayout.HitTest(island, IslandPanel.Chat, r.CenterX, r.CenterY, false, 0, 0, chat: true));
        }
        Assert.DoesNotContain(IslandPanel.Chat, IslandLayout.Tabs(chat: false));
        Assert.True(IslandLayout.ChatRow(island, IslandLayout.ChatRows(island) - 1).Bottom <= IslandLayout.ChatStatus(island).Y);
    }

    [Fact]
    public void Live_chat_keeps_the_island_out_and_opens_on_chat()
    {
        var island = new IslandController();
        island.SetChat(tab: true, live: true, TimeSpan.Zero);
        Assert.Equal(IslandMode.Compact, island.Mode);
        island.SetHovered(true, TimeSpan.Zero);
        Assert.Equal(IslandPanel.Chat, island.Panel);

        island.SetChat(tab: false, live: true, TimeSpan.Zero);
        Assert.False(island.ChatLive);
        Assert.Equal(IslandPanel.Media, island.Panel);
        island.SetHovered(false, TimeSpan.Zero);
        island.Update(TimeSpan.FromSeconds(1));
        Assert.Equal(IslandMode.Idle, island.Mode);
    }
}
