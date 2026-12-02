namespace Islet.Core.Widgets;

public enum TimerKind
{
    Focus,
    ShortBreak,
    LongBreak,
}

public enum TimerState
{
    Idle,
    Running,
    Paused,
}

public sealed record FocusSettings
{
    public const int MinMinutes = 1;
    public const int MaxMinutes = 180;

    public int FocusMinutes { get; init; } = 25;
    public int ShortBreakMinutes { get; init; } = 5;
    public int LongBreakMinutes { get; init; } = 15;
    public int SessionsBeforeLongBreak { get; init; } = 4;
    public bool AutoStartNext { get; init; }
    public bool Sound { get; init; } = true;
    public int DailyGoal { get; init; } = 8;

    public int Cycle => Math.Clamp(SessionsBeforeLongBreak, 1, 12);

    public int MinutesFor(TimerKind kind) => Clamp(kind switch
    {
        TimerKind.ShortBreak => ShortBreakMinutes,
        TimerKind.LongBreak => LongBreakMinutes,
        _ => FocusMinutes,
    });

    public FocusSettings WithMinutes(TimerKind kind, int minutes) => kind switch
    {
        TimerKind.ShortBreak => this with { ShortBreakMinutes = Clamp(minutes) },
        TimerKind.LongBreak => this with { LongBreakMinutes = Clamp(minutes) },
        _ => this with { FocusMinutes = Clamp(minutes) },
    };

    public static int Clamp(int minutes) => Math.Clamp(minutes, MinMinutes, MaxMinutes);
}

// What happened when a phase ran out: the finished phase with its real length, and the phase that comes next.
public sealed record PhaseEnd(TimerKind Finished, TimeSpan Length, TimerKind Next, bool NextStarted);

// Saved on every change so a running timer survives an app restart.
public sealed record FocusSnapshot(TimerKind Kind, TimerState State, DateTimeOffset EndsAt, TimeSpan Remaining, TimeSpan Length, int Completed, string Task);

// A Pomodoro cycle on the wall clock: focus, short break, and after every Nth focus session a long break.
public sealed class FocusTimer
{
    private DateTimeOffset _endsAt;
    private TimeSpan _pausedRemaining;

    public FocusSettings Settings { get; private set; } = new();
    public TimerKind Kind { get; private set; }
    public TimerState State { get; private set; }

    // Length of the current phase, including time added while it ran.
    public TimeSpan Length { get; private set; } = TimeSpan.FromMinutes(25);

    // Focus sessions finished in the current cycle (0 to Settings.Cycle).
    public int Completed { get; private set; }
    public string Task { get; set; } = "";

    public bool IsRunning => State == TimerState.Running;
    public bool IsPaused => State == TimerState.Paused;
    public bool IsActive => State != TimerState.Idle;
    public bool IsBreak => Kind != TimerKind.Focus;

    public void Configure(FocusSettings settings)
    {
        Settings = settings;
        if (!IsActive)
            Length = TimeSpan.FromMinutes(settings.MinutesFor(Kind));
        Completed = Math.Min(Completed, settings.Cycle);
    }

    public void Start(DateTimeOffset now)
    {
        if (IsActive)
            return;
        Length = TimeSpan.FromMinutes(Settings.MinutesFor(Kind));
        _endsAt = now + Length;
        State = TimerState.Running;
    }

    public void Pause(DateTimeOffset now)
    {
        if (!IsRunning)
            return;
        _pausedRemaining = Remaining(now);
        State = TimerState.Paused;
    }

    public void Resume(DateTimeOffset now)
    {
        if (!IsPaused)
            return;
        _endsAt = now + _pausedRemaining;
        State = TimerState.Running;
    }

    // The one primary action: start, pause or resume.
    public void Toggle(DateTimeOffset now)
    {
        switch (State)
        {
            case TimerState.Idle:
                Start(now);
                break;
            case TimerState.Running:
                Pause(now);
                break;
            default:
                Resume(now);
                break;
        }
    }

    // Adds time (or removes it, with a negative delta): to the phase in progress, or to the phase length while idle.
    // While idle it returns the new length in minutes, so the caller can keep it as the setting.
    public int? Adjust(TimeSpan delta, DateTimeOffset now)
    {
        if (!IsActive)
            return SetMinutes((int)Math.Round(Length.TotalMinutes + delta.TotalMinutes));
        var remaining = Remaining(now);
        var floor = TimeSpan.FromMinutes(1);
        var ceiling = TimeSpan.FromMinutes(FocusSettings.MaxMinutes);
        var target = remaining + delta;
        if (target < floor)
            target = remaining < floor ? remaining : floor;
        if (target > ceiling)
            target = remaining > ceiling ? remaining : ceiling;
        Length += target - remaining;
        if (IsRunning)
            _endsAt = now + target;
        else
            _pausedRemaining = target;
        return null;
    }

    // Sets the length of the current phase kind (preset chips). Applies now when idle; returns the clamped minutes.
    public int SetMinutes(int minutes)
    {
        var clamped = FocusSettings.Clamp(minutes);
        Settings = Settings.WithMinutes(Kind, clamped);
        if (!IsActive)
            Length = TimeSpan.FromMinutes(clamped);
        return clamped;
    }

    // Moves on to the next phase without counting the current one.
    public void Skip(DateTimeOffset now) => Advance(now, counted: false);

    // Back to a fresh cycle: idle on focus, no sessions done.
    public void Reset()
    {
        State = TimerState.Idle;
        Kind = TimerKind.Focus;
        Completed = 0;
        Length = TimeSpan.FromMinutes(Settings.MinutesFor(Kind));
    }

    public TimeSpan Remaining(DateTimeOffset now) => State switch
    {
        TimerState.Paused => _pausedRemaining,
        TimerState.Running => _endsAt > now ? _endsAt - now : TimeSpan.Zero,
        _ => Length,
    };

    public float Progress(DateTimeOffset now) =>
        IsActive && Length > TimeSpan.Zero ? Math.Clamp(1f - (float)(Remaining(now).TotalSeconds / Length.TotalSeconds), 0f, 1f) : 0f;

    // The phase end, once, when a running phase reaches zero.
    public PhaseEnd? Check(DateTimeOffset now)
    {
        if (!IsRunning || now < _endsAt)
            return null;
        var finished = Kind;
        var length = Length;
        // The next phase counts from when this one ended, so a wake from sleep doesn't stretch it.
        Advance(_endsAt, counted: true);
        return new PhaseEnd(finished, length, Kind, IsRunning);
    }

    public FocusSnapshot Snapshot(DateTimeOffset now) => new(Kind, State, _endsAt, Remaining(now), Length, Completed, Task);

    // Returns the phase that ended while the app was closed, if any.
    public PhaseEnd? Restore(FocusSnapshot snapshot, DateTimeOffset now)
    {
        Kind = snapshot.Kind;
        State = snapshot.State;
        Completed = Math.Clamp(snapshot.Completed, 0, Settings.Cycle);
        Task = snapshot.Task;
        _endsAt = snapshot.EndsAt;
        _pausedRemaining = snapshot.Remaining;
        Length = State != TimerState.Idle && snapshot.Length > TimeSpan.Zero ? snapshot.Length : TimeSpan.FromMinutes(Settings.MinutesFor(Kind));
        return Check(now);
    }

    private void Advance(DateTimeOffset now, bool counted)
    {
        var next = Kind switch
        {
            TimerKind.Focus when counted && Completed + 1 >= Settings.Cycle => TimerKind.LongBreak,
            TimerKind.Focus => TimerKind.ShortBreak,
            _ => TimerKind.Focus,
        };
        if (Kind == TimerKind.Focus && counted)
            Completed = Math.Min(Completed + 1, Settings.Cycle);
        else if (Kind == TimerKind.LongBreak)
            Completed = 0;
        Kind = next;
        Length = TimeSpan.FromMinutes(Settings.MinutesFor(next));
        State = TimerState.Idle;
        if (counted && Settings.AutoStartNext)
        {
            _endsAt = now + Length;
            State = TimerState.Running;
        }
    }

    public static string Format(TimeSpan remaining) =>
        remaining.TotalHours >= 1
            ? $"{(int)remaining.TotalHours}:{remaining.Minutes:00}:{remaining.Seconds:00}"
            : $"{(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}";
}
