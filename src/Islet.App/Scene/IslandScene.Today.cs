using System.Globalization;
using Islet.Core.Geometry;
using Islet.Core.Island;
using Islet.Core.Widgets;
using SkiaSharp;

namespace Islet.App.Scene;

internal sealed partial class IslandScene
{
    private static readonly SKColor FocusColor = new(0xFF, 0x7A, 0x59);
    private static readonly SKColor BreakColor = new(0x5E, 0xE0, 0xA8);

    private static SKColor PhaseColor(FocusTimer timer) => timer.IsBreak ? BreakColor : FocusColor;

    private void DrawToday(SKCanvas canvas, RectF rect, PanelView view, byte alpha)
    {
        var culture = CultureInfo.CurrentCulture;
        var now = DateTime.Now;
        DrawText(canvas, Strings.Today_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 140f);
        DrawText(canvas, now.ToString("t", culture), rect.X + 20f, rect.Y + 92f, 36f, _bold, Primary.WithAlpha(alpha), 180f);
        DrawText(canvas, now.ToString("dddd, d MMMM", culture), rect.X + 21f, rect.Y + 116f, 13f, _regular, Secondary.WithAlpha(alpha), 180f);
        if (view.NextEvent is { } next)
        {
            var when = next.AllDay ? Strings.Today_AllDay : next.Start.LocalDateTime.ToString("t", culture);
            _fill.Color = FocusColor.WithAlpha(alpha);
            canvas.DrawCircle(rect.X + 24f, rect.Y + 136f, 3f, _fill);
            DrawText(canvas, when, rect.X + 32f, rect.Y + 140f, 12f, _bold, Primary.WithAlpha(alpha), 60f);
            DrawText(canvas, next.Subject, rect.X + 92f, rect.Y + 140f, 12f, _regular, Secondary.WithAlpha(alpha), 108f);
        }

        if (view.Weather is { } weather)
        {
            DrawText(canvas, weather.TemperatureText, rect.X + 20f, rect.Bottom - 24f, 20f, _bold, Primary.WithAlpha(alpha), 60f);
            DrawText(canvas, weather.Summary, rect.X + 74f, rect.Bottom - 34f, 12f, _bold, Primary.WithAlpha(alpha), 120f);
            DrawText(canvas, weather.Place, rect.X + 74f, rect.Bottom - 19f, 11f, _regular, Secondary.WithAlpha(alpha), 120f);
        }
        else
        {
            DrawText(canvas, Strings.Today_WeatherHint, rect.X + 20f, rect.Bottom - 24f, 11f, _regular, Secondary.WithAlpha(alpha), 180f);
        }

        DrawTimerCard(canvas, IslandLayout.TimerCard(rect), rect, view, alpha);
    }

    private static string PhaseName(TimerKind kind) => kind switch
    {
        TimerKind.ShortBreak => Strings.Focus_ShortBreak,
        TimerKind.LongBreak => Strings.Focus_LongBreak,
        _ => Strings.Focus_Title,
    };

    private static string TimerStatus(FocusTimer timer) => timer.State switch
    {
        TimerState.Paused => Strings.Timer_Paused,
        TimerState.Running => timer.IsBreak ? Strings.Timer_OnBreak : Strings.Timer_Focusing,
        _ => timer.IsBreak ? Strings.Focus_BreakReady : Strings.Focus_Ready,
    };

    private static string PrimaryLabel(FocusTimer timer) => timer.State switch
    {
        TimerState.Running => Strings.Timer_Pause,
        TimerState.Paused => Strings.Timer_Resume,
        _ => timer.IsBreak ? Strings.Focus_StartBreak : Strings.Focus_Start,
    };

    private void DrawTimerCard(SKCanvas canvas, RectF card, RectF island, PanelView view, byte alpha)
    {
        var focus = view.Focus;
        var timer = focus.Timer;
        var color = PhaseColor(timer);
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * (view.Hovered == 40 ? 0.1f : 0.07f)));
        canvas.DrawRoundRect(ToSk(card), 16f, 16f, _fill);

        var center = new SKPoint(card.X + 40f, card.Y + 40f);
        DrawRing(canvas, center, 24f, 5f, timer.Progress(focus.Now), color, alpha);
        if (timer.IsActive)
            DrawRingHead(canvas, center, 24f, 5f, timer.Progress(focus.Now), color, alpha);

        DrawText(canvas, FocusTimer.Format(timer.Remaining(focus.Now)), card.X + 78f, card.Y + 38f, 22f, _bold, Primary.WithAlpha(alpha), card.Width - 96f);
        DrawText(canvas, TimerStatus(timer), card.X + 79f, card.Y + 55f, 11f, _regular, Secondary.WithAlpha(alpha), card.Width - 86f);
        DrawCycleDots(canvas, card.X + 82f, card.Y + 66f, timer, alpha);
        DrawOpenGlyph(canvas, new RectF(card.Right - 22f, card.Y + 10f, 12f, 12f), Secondary.WithAlpha(alpha));

        string[] labels = [PrimaryLabel(timer), Strings.Focus_Skip, Strings.Focus_Reset];
        for (var i = 0; i < labels.Length; i++)
        {
            var button = IslandLayout.TimerButton(island, i);
            var hovered = view.Hovered == i;
            var primary = i == 0;
            _fill.Color = primary
                ? color.WithAlpha((byte)(alpha * (hovered ? 0.42f : 0.3f)))
                : new SKColor(255, 255, 255, (byte)(alpha * (hovered ? 0.16f : 0.09f)));
            canvas.DrawRoundRect(ToSk(button), 14f, 14f, _fill);
            var ink = i == 2 && !timer.IsActive && timer.Completed == 0 && !timer.IsBreak ? Secondary : Primary;
            DrawText(canvas, labels[i], button.CenterX, button.CenterY + 4f, 11.5f, _bold, ink.WithAlpha(alpha), button.Width - 6f, SKTextAlign.Center);
        }
    }

    // One dot per focus session before the long break; finished ones are filled.
    private void DrawCycleDots(SKCanvas canvas, float x, float y, FocusTimer timer, byte alpha, float radius = 2.5f, float gap = 9f)
    {
        var cycle = timer.Settings.Cycle;
        for (var i = 0; i < cycle; i++)
        {
            var done = i < timer.Completed;
            var current = !done && i == timer.Completed && timer.Kind == TimerKind.Focus && timer.IsActive;
            _fill.Color = done ? FocusColor.WithAlpha(alpha) : current ? FocusColor.WithAlpha((byte)(alpha * 0.55f)) : new SKColor(255, 255, 255, (byte)(alpha * 0.18f));
            canvas.DrawCircle(x + i * gap, y, radius, _fill);
        }
    }

    private void DrawRing(SKCanvas canvas, SKPoint center, float radius, float width, float progress, SKColor color, byte alpha)
    {
        _stroke.StrokeWidth = width;
        _stroke.StrokeCap = SKStrokeCap.Round;
        _stroke.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.1f));
        canvas.DrawCircle(center, radius, _stroke);
        if (progress <= 0f)
            return;
        _stroke.Color = color.WithAlpha(alpha);
        canvas.DrawArc(SKRect.Create(center.X - radius, center.Y - radius, radius * 2f, radius * 2f), -90f, 360f * Math.Clamp(progress, 0f, 1f), false, _stroke);
    }

    // A small bright dot at the leading end of the arc, so a running timer reads as moving.
    private void DrawRingHead(SKCanvas canvas, SKPoint center, float radius, float width, float progress, SKColor color, byte alpha)
    {
        var angle = (-90f + 360f * Math.Clamp(progress, 0f, 1f)) * MathF.PI / 180f;
        var head = new SKPoint(center.X + radius * MathF.Cos(angle), center.Y + radius * MathF.Sin(angle));
        _fill.Color = color.WithAlpha((byte)(alpha * 0.35f));
        canvas.DrawCircle(head, width * 1.1f, _fill);
        _fill.Color = SKColors.White.WithAlpha(alpha);
        canvas.DrawCircle(head, width * 0.38f, _fill);
    }

    private void DrawFocus(SKCanvas canvas, RectF rect, PanelView view, TimeSpan time, byte alpha)
    {
        var focus = view.Focus;
        var timer = focus.Timer;
        var color = PhaseColor(timer);

        var back = IslandLayout.FocusBack(rect);
        if (view.Hovered == 30)
        {
            _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.1f));
            canvas.DrawCircle(back.CenterX, back.CenterY, back.Width / 2f, _fill);
        }
        _stroke.Color = Primary.WithAlpha(alpha);
        _stroke.StrokeWidth = 2f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        canvas.DrawLine(back.CenterX + 3f, back.CenterY - 6f, back.CenterX - 3f, back.CenterY, _stroke);
        canvas.DrawLine(back.CenterX - 3f, back.CenterY, back.CenterX + 3f, back.CenterY + 6f, _stroke);
        DrawText(canvas, Strings.Focus_Title, back.Right + 6f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 62f);

        DrawFocusRing(canvas, rect, view, focus, color, alpha);
        DrawFocusTask(canvas, rect, view, focus, time, alpha);

        for (var i = 0; i < IslandLayout.FocusChips && i < focus.Presets.Length; i++)
        {
            var chip = IslandLayout.FocusChip(rect, i);
            var minutes = focus.Presets[i];
            var selected = minutes == timer.Settings.MinutesFor(timer.Kind);
            var hovered = view.Hovered == 20 + i;
            _fill.Color = selected
                ? color.WithAlpha((byte)(alpha * 0.28f))
                : new SKColor(255, 255, 255, (byte)(alpha * (hovered ? 0.14f : 0.07f)));
            canvas.DrawRoundRect(ToSk(chip), 13f, 13f, _fill);
            DrawText(canvas, Loc.F(Strings.Focus_Minutes, minutes), chip.CenterX, chip.CenterY + 4f, 11.5f, _bold,
                (selected ? Primary : Secondary).WithAlpha(alpha), chip.Width - 4f, SKTextAlign.Center);
        }

        DrawFocusStats(canvas, IslandLayout.FocusStats(rect), focus, alpha);

        string[] labels = [PrimaryLabel(timer), Strings.Focus_AddFive, Strings.Focus_Skip, Strings.Focus_Reset];
        for (var i = 0; i < labels.Length; i++)
        {
            var button = IslandLayout.FocusControl(rect, i);
            var hovered = view.Hovered == i;
            var enabled = i != 1 || timer.IsActive;
            _fill.Color = i == 0
                ? color.WithAlpha((byte)(alpha * (hovered ? 0.5f : 0.36f)))
                : new SKColor(255, 255, 255, (byte)(alpha * (hovered && enabled ? 0.16f : 0.08f)));
            canvas.DrawRoundRect(ToSk(button), 15f, 15f, _fill);
            DrawText(canvas, labels[i], button.CenterX, button.CenterY + 4.5f, 12f, _bold, (enabled ? Primary : Secondary).WithAlpha(alpha),
                button.Width - 8f, SKTextAlign.Center);
        }
    }

    private void DrawFocusRing(SKCanvas canvas, RectF rect, PanelView view, FocusView focus, SKColor color, byte alpha)
    {
        var timer = focus.Timer;
        var ring = IslandLayout.FocusRing(rect);
        var center = new SKPoint(ring.CenterX, ring.CenterY);
        var radius = ring.Width / 2f - 8f;
        var progress = timer.Progress(focus.Now);

        // A soft glow in the phase colour behind the ring while it runs.
        if (timer.IsRunning)
        {
            using var glow = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateRadialGradient(center, radius + 14f,
                    [color.WithAlpha((byte)(alpha * 0.16f)), color.WithAlpha(0)], [0.55f, 1f], SKShaderTileMode.Clamp),
            };
            canvas.DrawCircle(center, radius + 14f, glow);
        }

        DrawRing(canvas, center, radius, 8f, progress, color, alpha);
        if (timer.IsActive)
            DrawRingHead(canvas, center, radius, 8f, progress, color, alpha);

        var remaining = timer.Remaining(focus.Now);
        var ink = timer.IsPaused ? Secondary : Primary;
        DrawText(canvas, FocusTimer.Format(remaining), center.X, center.Y + 6f, remaining.TotalHours >= 1 ? 24f : 30f, _bold, ink.WithAlpha(alpha),
            radius * 1.7f, SKTextAlign.Center);
        DrawText(canvas, timer.IsPaused ? Strings.Timer_Paused : PhaseName(timer.Kind), center.X, center.Y - 22f, 11.5f, _bold,
            color.WithAlpha(alpha), radius * 1.5f, SKTextAlign.Center);

        var cycle = timer.Settings.Cycle;
        const float gap = 11f;
        DrawCycleDots(canvas, center.X - (cycle - 1) * gap / 2f, center.Y + 26f, timer, alpha, 3f, gap);

        for (var i = 0; i < 2; i++)
        {
            var step = IslandLayout.FocusStep(rect, i);
            var hovered = view.Hovered == 10 + i;
            _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * (hovered ? 0.2f : 0.1f)));
            canvas.DrawCircle(step.CenterX, step.CenterY, step.Width / 2f, _fill);
            _stroke.Color = Primary.WithAlpha(alpha);
            _stroke.StrokeWidth = 1.8f;
            _stroke.StrokeCap = SKStrokeCap.Round;
            canvas.DrawLine(step.CenterX - 5f, step.CenterY, step.CenterX + 5f, step.CenterY, _stroke);
            if (i == 1)
                canvas.DrawLine(step.CenterX, step.CenterY - 5f, step.CenterX, step.CenterY + 5f, _stroke);
        }
    }

    private void DrawFocusTask(SKCanvas canvas, RectF rect, PanelView view, FocusView focus, TimeSpan time, byte alpha)
    {
        var input = IslandLayout.FocusTask(rect);
        var typing = focus.TaskDraft is not null;
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * (typing ? 0.14f : view.InputHovered ? 0.1f : 0.07f)));
        canvas.DrawRoundRect(ToSk(input), 11f, 11f, _fill);
        var textX = input.X + 12f;
        var baseline = input.CenterY + 4.5f;
        var text = focus.TaskDraft ?? focus.Timer.Task;
        if (text.Length > 0)
        {
            var width = DrawFieldText(canvas, text, textX, baseline, input.Width - 24f, alpha);
            if (typing)
                DrawCaret(canvas, textX + width, input, time, alpha);
        }
        else
        {
            if (typing)
                DrawCaret(canvas, textX, input, time, alpha);
            DrawText(canvas, Strings.Focus_TaskPlaceholder, textX + (typing ? 6f : 0f), baseline, 12f, _regular, Secondary.WithAlpha(alpha), input.Width - 24f);
        }
    }

    private void DrawFocusStats(SKCanvas canvas, RectF card, FocusView focus, byte alpha)
    {
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.06f));
        canvas.DrawRoundRect(ToSk(card), 14f, 14f, _fill);

        var left = card.X + 12f;
        DrawText(canvas, Strings.Focus_TodayLabel, left, card.Y + 20f, 11f, _regular, Secondary.WithAlpha(alpha), 90f);
        DrawText(canvas, FocusHistory.FormatMinutes(focus.TodayMinutes), left, card.Y + 44f, 20f, _bold, Primary.WithAlpha(alpha), 96f);

        var goal = Math.Max(1, focus.Timer.Settings.DailyGoal);
        DrawText(canvas, Loc.F(Strings.Focus_SessionsOfGoal, focus.TodaySessions, goal), left, card.Y + 62f, 11f, _regular,
            Secondary.WithAlpha(alpha), 96f);
        var bar = new SKRect(left, card.Bottom - 16f, left + 90f, card.Bottom - 12f);
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.12f));
        canvas.DrawRoundRect(bar, 2f, 2f, _fill);
        var share = Math.Clamp(focus.TodaySessions / (float)goal, 0f, 1f);
        if (share > 0f)
        {
            _fill.Color = (share >= 1f ? BreakColor : FocusColor).WithAlpha(alpha);
            canvas.DrawRoundRect(new SKRect(bar.Left, bar.Top, bar.Left + bar.Width * share, bar.Bottom), 2f, 2f, _fill);
        }

        // Minutes per day for the last week, today on the right.
        var chart = new RectF(card.X + 114f, card.Y + 14f, card.Right - 12f - (card.X + 114f), card.Height - 28f);
        var max = Math.Max(30, focus.Week.Max());
        var step = chart.Width / focus.Week.Length;
        var barWidth = Math.Min(10f, step - 4f);
        for (var i = 0; i < focus.Week.Length; i++)
        {
            var x = chart.X + i * step + (step - barWidth) / 2f;
            var height = Math.Max(3f, chart.Height * focus.Week[i] / max);
            var today = i == focus.Week.Length - 1;
            _fill.Color = focus.Week[i] == 0
                ? new SKColor(255, 255, 255, (byte)(alpha * 0.1f))
                : (today ? FocusColor : FocusColor.WithAlpha(150)).WithAlpha((byte)(alpha * (today ? 1f : 0.55f)));
            canvas.DrawRoundRect(new SKRect(x, chart.Bottom - height, x + barWidth, chart.Bottom), 3f, 3f, _fill);
        }
        DrawText(canvas, Strings.Focus_Week, chart.X, card.Bottom - 2f, 9.5f, _regular, Secondary.WithAlpha(alpha), chart.Width);
    }

    private void DrawTimerCompact(SKCanvas canvas, RectF rect, PanelView view, float alpha)
    {
        var a = (byte)(255 * alpha);
        var timer = view.Focus.Timer;
        var now = view.Focus.Now;
        var color = PhaseColor(timer);
        var center = new SKPoint(rect.X + rect.Height / 2f + 2f, rect.CenterY);
        DrawRing(canvas, center, 8f, 3f, timer.Progress(now), color, a);

        var label = timer.IsPaused ? Strings.Timer_Paused
            : timer.Task.Length > 0 && !timer.IsBreak ? timer.Task
            : PhaseName(timer.Kind);
        DrawText(canvas, label, center.X + 16f, rect.CenterY + 4.5f, 12f, _bold, Primary.WithAlpha(a), rect.Width - 110f);
        DrawText(canvas, FocusTimer.Format(timer.Remaining(now)), rect.Right - 16f, rect.CenterY + 4.5f, 13f, _bold,
            (timer.IsPaused ? Secondary : color).WithAlpha(a), 70f, SKTextAlign.Right);
    }

    // Arrow out of a box: "opens a bigger view".
    private void DrawOpenGlyph(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.4f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        canvas.DrawLine(r.X + 3f, r.Bottom - 3f, r.Right, r.Y, _stroke);
        canvas.DrawLine(r.Right - 5f, r.Y, r.Right, r.Y, _stroke);
        canvas.DrawLine(r.Right, r.Y, r.Right, r.Y + 5f, _stroke);
    }

    private void DrawClockGlyph(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.5f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        canvas.DrawCircle(r.CenterX, r.CenterY, r.Width / 2f - 0.5f, _stroke);
        canvas.DrawLine(r.CenterX, r.CenterY, r.CenterX, r.Y + 3.5f, _stroke);
        canvas.DrawLine(r.CenterX, r.CenterY, r.Right - 4f, r.CenterY + 1.5f, _stroke);
    }
}
