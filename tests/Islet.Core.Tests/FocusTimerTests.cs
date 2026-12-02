using Islet.Core.Island;
using Islet.Core.Widgets;

namespace Islet.Core.Tests;

public class FocusTimerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(double minutes) => T0.AddMinutes(minutes);

    private static FocusTimer Timer(FocusSettings? settings = null)
    {
        var timer = new FocusTimer();
        timer.Configure(settings ?? new FocusSettings());
        return timer;
    }

    [Fact]
    public void Counts_down_and_ends_once()
    {
        var timer = Timer();
        timer.Start(At(0));
        Assert.Equal(TimeSpan.FromMinutes(15), timer.Remaining(At(10)));
        Assert.Equal(0.4f, timer.Progress(At(10)), 3);
        Assert.Null(timer.Check(At(24)));
        var ended = timer.Check(At(25));
        Assert.Equal(new PhaseEnd(TimerKind.Focus, TimeSpan.FromMinutes(25), TimerKind.ShortBreak, false), ended);
        Assert.Null(timer.Check(At(26)));
        Assert.False(timer.IsActive);
        Assert.Equal(1, timer.Completed);
    }

    [Fact]
    public void Idle_timer_shows_the_full_length_of_the_next_phase()
    {
        var timer = Timer(new FocusSettings { ShortBreakMinutes = 7 });
        timer.Start(At(0));
        timer.Check(At(25));
        Assert.Equal(TimerKind.ShortBreak, timer.Kind);
        Assert.Equal(TimeSpan.FromMinutes(7), timer.Remaining(At(30)));
        Assert.Equal(0f, timer.Progress(At(30)));
    }

    [Fact]
    public void Every_nth_focus_session_is_followed_by_a_long_break()
    {
        var timer = Timer(new FocusSettings { SessionsBeforeLongBreak = 2, AutoStartNext = true });
        timer.Start(At(0));
        Assert.Equal(TimerKind.ShortBreak, timer.Check(At(25))!.Next);
        Assert.Equal(TimerKind.Focus, timer.Check(At(30))!.Next);
        var ended = timer.Check(At(55))!;
        Assert.Equal(TimerKind.LongBreak, ended.Next);
        Assert.Equal(2, timer.Completed);
        Assert.Equal(TimerKind.Focus, timer.Check(At(70))!.Next);
        Assert.Equal(0, timer.Completed);
    }

    [Fact]
    public void Auto_start_runs_the_next_phase_from_when_the_last_one_ended()
    {
        var timer = Timer(new FocusSettings { AutoStartNext = true });
        timer.Start(At(0));
        // Checked late, as after a sleep: the break still ends 5 minutes after the focus session did.
        var ended = timer.Check(At(27))!;
        Assert.True(ended.NextStarted);
        Assert.True(timer.IsRunning);
        Assert.Equal(TimeSpan.FromMinutes(3), timer.Remaining(At(27)));
    }

    [Fact]
    public void Without_auto_start_the_next_phase_waits()
    {
        var timer = Timer();
        timer.Start(At(0));
        Assert.False(timer.Check(At(25))!.NextStarted);
        Assert.Equal(TimerState.Idle, timer.State);
        timer.Toggle(At(40));
        Assert.Equal(TimeSpan.FromMinutes(5), timer.Remaining(At(40)));
    }

    [Fact]
    public void Pause_freezes_the_remaining_time()
    {
        var timer = Timer();
        timer.Start(At(0));
        timer.Toggle(At(10));
        Assert.True(timer.IsPaused);
        Assert.Equal(TimeSpan.FromMinutes(15), timer.Remaining(At(50)));
        Assert.Null(timer.Check(At(50)));
        timer.Toggle(At(50));
        Assert.Null(timer.Check(At(64)));
        Assert.NotNull(timer.Check(At(65)));
    }

    [Fact]
    public void Adjusting_while_idle_changes_the_phase_length_and_setting()
    {
        var timer = Timer();
        Assert.Equal(26, timer.Adjust(TimeSpan.FromMinutes(1), At(0)));
        Assert.Equal(TimeSpan.FromMinutes(26), timer.Remaining(At(0)));
        Assert.Equal(26, timer.Settings.FocusMinutes);
        timer.SetMinutes(500);
        Assert.Equal(FocusSettings.MaxMinutes, timer.Settings.FocusMinutes);
        timer.SetMinutes(0);
        Assert.Equal(FocusSettings.MinMinutes, timer.Settings.FocusMinutes);
    }

    [Fact]
    public void Adjusting_a_running_phase_moves_its_end_and_never_below_a_minute()
    {
        var timer = Timer();
        timer.Start(At(0));
        Assert.Null(timer.Adjust(TimeSpan.FromMinutes(5), At(10)));
        Assert.Equal(TimeSpan.FromMinutes(20), timer.Remaining(At(10)));
        Assert.Equal(TimeSpan.FromMinutes(30), timer.Length);
        Assert.Equal(25, timer.Settings.FocusMinutes);

        timer.Adjust(TimeSpan.FromMinutes(-60), At(10));
        Assert.Equal(TimeSpan.FromMinutes(1), timer.Remaining(At(10)));
        Assert.NotNull(timer.Check(At(11)));
    }

    [Fact]
    public void Adjusting_a_paused_phase_changes_what_is_left()
    {
        var timer = Timer();
        timer.Start(At(0));
        timer.Pause(At(5));
        timer.Adjust(TimeSpan.FromMinutes(-1), At(9));
        Assert.Equal(TimeSpan.FromMinutes(19), timer.Remaining(At(30)));
    }

    [Fact]
    public void Skip_moves_on_without_counting_the_session()
    {
        var timer = Timer();
        timer.Start(At(0));
        timer.Skip(At(3));
        Assert.Equal(TimerKind.ShortBreak, timer.Kind);
        Assert.Equal(0, timer.Completed);
        Assert.False(timer.IsActive);
        timer.Skip(At(4));
        Assert.Equal(TimerKind.Focus, timer.Kind);
    }

    [Fact]
    public void Reset_starts_a_fresh_cycle()
    {
        var timer = Timer(new FocusSettings { AutoStartNext = true });
        timer.Start(At(0));
        timer.Check(At(25));
        timer.Reset();
        Assert.Equal(TimerKind.Focus, timer.Kind);
        Assert.Equal(TimerState.Idle, timer.State);
        Assert.Equal(0, timer.Completed);
    }

    [Fact]
    public void Restores_a_running_phase_after_a_restart()
    {
        var timer = Timer();
        timer.Task = "Write docs";
        timer.Start(At(0));
        var saved = timer.Snapshot(At(10));

        var restored = Timer();
        Assert.Null(restored.Restore(saved, At(12)));
        Assert.True(restored.IsRunning);
        Assert.Equal(TimeSpan.FromMinutes(13), restored.Remaining(At(12)));
        Assert.Equal("Write docs", restored.Task);
    }

    [Fact]
    public void A_phase_that_ended_while_closed_is_reported_on_restore()
    {
        var timer = Timer();
        timer.Start(At(0));
        var saved = timer.Snapshot(At(10));

        var restored = Timer();
        var ended = restored.Restore(saved, At(40));
        Assert.Equal(TimerKind.Focus, ended!.Finished);
        Assert.Equal(TimerKind.ShortBreak, restored.Kind);
        Assert.Equal(1, restored.Completed);
    }

    [Fact]
    public void Restores_a_paused_phase_with_its_remaining_time()
    {
        var timer = Timer();
        timer.Start(At(0));
        timer.Pause(At(20));
        var restored = Timer();
        restored.Restore(timer.Snapshot(At(20)), At(300));
        Assert.True(restored.IsPaused);
        Assert.Equal(TimeSpan.FromMinutes(5), restored.Remaining(At(300)));
    }

    [Fact]
    public void New_durations_apply_to_the_next_phase_not_the_running_one()
    {
        var timer = Timer();
        timer.Start(At(0));
        timer.Configure(new FocusSettings { FocusMinutes = 50 });
        Assert.Equal(TimeSpan.FromMinutes(15), timer.Remaining(At(10)));
        timer.Reset();
        Assert.Equal(TimeSpan.FromMinutes(50), timer.Remaining(At(10)));
    }

    [Theory]
    [InlineData(247, "04:07")]
    [InlineData(3725, "1:02:05")]
    public void Formats_minutes_and_seconds(int seconds, string text) => Assert.Equal(text, FocusTimer.Format(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void History_totals_today_and_the_last_week()
    {
        var history = new FocusHistory();
        var today = DateTimeOffset.Now;
        history.Add(new FocusEntry(today, 25, "a"));
        history.Add(new FocusEntry(today, 50, "b"));
        history.Add(new FocusEntry(today.AddDays(-2), 30, ""));
        history.Add(new FocusEntry(today.AddDays(-9), 30, ""));

        var day = DateOnly.FromDateTime(today.LocalDateTime);
        Assert.Equal((75, 2), history.Day(day));
        var week = history.Week(day);
        Assert.Equal(7, week.Length);
        Assert.Equal(75, week[6]);
        Assert.Equal(30, week[4]);
        Assert.Equal(105, week.Sum());
    }

    [Fact]
    public void History_drops_entries_older_than_sixty_days()
    {
        var history = new FocusHistory();
        var now = DateTimeOffset.Now;
        history.Add(new FocusEntry(now.AddDays(-61), 25, ""));
        history.Add(new FocusEntry(now, 25, ""));
        Assert.Single(history.Entries);
    }

    [Theory]
    [InlineData(45, "45m")]
    [InlineData(120, "2h")]
    [InlineData(100, "1h 40m")]
    public void Formats_focus_minutes(int minutes, string text) => Assert.Equal(text, FocusHistory.FormatMinutes(minutes));

    [Fact]
    public void Focus_view_controls_fit_inside_the_panel_and_hit_test()
    {
        var shape = IslandLayout.For(IslandMode.Expanded, IslandPanel.Focus);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        for (var i = 0; i < IslandLayout.FocusControls; i++)
        {
            var control = IslandLayout.FocusControl(island, i);
            Assert.True(control.Bottom <= island.Bottom && control.Right <= island.Right + 0.01f);
            Assert.Equal(new IslandHit(HitKind.FocusControl, i), IslandLayout.HitTest(island, IslandPanel.Focus, control.CenterX, control.CenterY, false, 0, 0));
        }
        for (var i = 0; i < IslandLayout.FocusChips; i++)
        {
            var chip = IslandLayout.FocusChip(island, i);
            Assert.Equal(new IslandHit(HitKind.FocusChip, i), IslandLayout.HitTest(island, IslandPanel.Focus, chip.CenterX, chip.CenterY, false, 0, 0));
        }
        var ring = IslandLayout.FocusRing(island);
        Assert.True(ring.Bottom < IslandLayout.FocusControl(island, 0).Y);
        Assert.Equal(HitKind.FocusRing, IslandLayout.HitTest(island, IslandPanel.Focus, ring.CenterX, ring.CenterY, false, 0, 0)?.Kind);
        var minus = IslandLayout.FocusStep(island, 0);
        Assert.Equal(new IslandHit(HitKind.FocusStep, 0), IslandLayout.HitTest(island, IslandPanel.Focus, minus.CenterX, minus.CenterY, false, 0, 0));
        Assert.True(IslandLayout.FocusStats(island).Height > 60f);
        // The title and back chevron stay clear of the tab row.
        Assert.True(IslandLayout.FocusBack(island).Right + 6f + 62f <= IslandLayout.Tab(island, IslandPanel.Media).X);
    }

    [Fact]
    public void Today_card_opens_the_focus_view_outside_its_buttons()
    {
        var shape = IslandLayout.For(IslandMode.Expanded, IslandPanel.Today);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        var card = IslandLayout.TimerCard(island);
        Assert.Equal(HitKind.TimerCard, IslandLayout.HitTest(island, IslandPanel.Today, card.X + 30f, card.Y + 30f, false, 0, 0)?.Kind);
        var button = IslandLayout.TimerButton(island, 1);
        Assert.Equal(new IslandHit(HitKind.TimerButton, 1), IslandLayout.HitTest(island, IslandPanel.Today, button.CenterX, button.CenterY, false, 0, 0));
    }

    [Fact]
    public void Focus_view_has_no_tab_of_its_own()
    {
        Assert.DoesNotContain(IslandPanel.Focus, IslandLayout.Tabs(false));
        Assert.DoesNotContain(IslandPanel.Focus, IslandLayout.Tabs(true));
    }
}
