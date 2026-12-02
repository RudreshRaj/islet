using Islet.Core.Notifications;

namespace Islet.Core.Tests;

public class NotificationFeedTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GroupsByAppNewestFirst()
    {
        var groups = NotificationFeed.Group(
        [
            new NotificationItem(1, "wa", "WhatsApp", "Mum", "Lunch?", T0),
            new NotificationItem(2, "mail", "Mail", "Invoice", "", T0.AddMinutes(1)),
            new NotificationItem(3, "wa", "WhatsApp", "Team", "Standup", T0.AddMinutes(2)),
        ]);

        Assert.Equal(["wa", "mail"], groups.Select(g => g.AppId));
        Assert.Equal("Team", groups[0].Latest.Title);
        Assert.Equal(1, groups[0].More);
        Assert.Equal([3u, 1u], groups[0].Ids);
    }

    [Theory]
    [InlineData(20, "now")]
    [InlineData(300, "5m")]
    [InlineData(7200, "2h")]
    [InlineData(200000, "2d")]
    public void FormatsAge(int seconds, string expected) => Assert.Equal(expected, NotificationFeed.Ago(TimeSpan.FromSeconds(seconds)));
}
