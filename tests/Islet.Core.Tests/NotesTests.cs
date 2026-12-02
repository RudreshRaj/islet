using Islet.Core.Notes;

namespace Islet.Core.Tests;

public class NotesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 14, 20, 0, TimeSpan.FromHours(5.5));

    [Theory]
    [InlineData("call Sam in 10m", "call Sam", 10)]
    [InlineData("in 2 hours stretch", "stretch", 120)]
    [InlineData("tea in 1h30m", "tea", 90)]
    [InlineData("deploy in 45 minutes", "deploy", 45)]
    [InlineData("in 5 min", "Reminder", 5)]
    public void ParsesRelativeTimes(string input, string text, int minutes)
    {
        var (parsed, at) = ReminderParser.Parse(input, Now);
        Assert.Equal(text, parsed);
        Assert.Equal(Now.AddMinutes(minutes), at);
    }

    [Theory]
    [InlineData("standup at 5pm", "standup", 0, 17, 0)]
    [InlineData("at 9:30am gym", "gym", 1, 9, 30)]
    [InlineData("call mom at 18:45", "call mom", 0, 18, 45)]
    [InlineData("review tomorrow at 10am", "review", 1, 10, 0)]
    [InlineData("pick up at 5", "pick up", 0, 17, 0)]
    public void ParsesClockTimes(string input, string text, int days, int hour, int minute)
    {
        var (parsed, at) = ReminderParser.Parse(input, Now);
        Assert.Equal(text, parsed);
        var day = Now.Date.AddDays(days);
        Assert.Equal(new DateTimeOffset(day.Year, day.Month, day.Day, hour, minute, 0, Now.Offset), at);
    }

    [Theory]
    [InlineData("buy milk")]
    [InlineData("look at 3 files today")]
    [InlineData("in a while")]
    public void PlainNotesHaveNoReminder(string input)
    {
        var (parsed, at) = ReminderParser.Parse(input, Now);
        Assert.Equal(input, parsed);
        Assert.Null(at);
    }

    [Fact]
    public void RemindersFireOnce()
    {
        var book = new NoteBook();
        book.Add("buy milk", Now);
        book.Add("tea in 10m", Now);
        Assert.Null(book.Add("   ", Now));
        Assert.Equal("tea", book.Notes[0].Text);
        Assert.Equal(Now.AddMinutes(10), book.NextReminder);
        Assert.Empty(book.TakeDue(Now.AddMinutes(9)));
        Assert.Single(book.TakeDue(Now.AddMinutes(10)));
        Assert.Empty(book.TakeDue(Now.AddMinutes(11)));
        Assert.Null(book.NextReminder);
        book.Remove(0);
        Assert.Equal("buy milk", Assert.Single(book.Notes).Text);
    }
}
