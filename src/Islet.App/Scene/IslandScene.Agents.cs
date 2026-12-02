using Islet.Core.Agents;
using Islet.Core.Geometry;
using Islet.Core.Island;
using SkiaSharp;

namespace Islet.App.Scene;

internal sealed partial class IslandScene
{
    private static readonly SKColor Working = new(0x5C, 0xC8, 0xFF);

    private static SKColor StateColor(AgentState state) => state switch
    {
        AgentState.Working => Working,
        AgentState.Waiting => Warning,
        AgentState.Done => Accent,
        _ => Secondary,
    };

    private void DrawAgents(SKCanvas canvas, RectF rect, AgentSessions agents, int hovered, TimeSpan time, byte alpha)
    {
        if (agents.Asking is { Ask: { Current: { } question } ask } asking)
        {
            DrawAsk(canvas, rect, asking.Project, ask, question, hovered, alpha);
            return;
        }
        DrawText(canvas, Strings.Agents_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 140f);
        var sessions = agents.Sessions;
        if (sessions.Count == 0)
        {
            DrawText(canvas, Strings.Agents_Empty, rect.CenterX, rect.CenterY + 2f, 14f, _bold, Primary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            DrawText(canvas, Strings.Agents_EmptyHint, rect.CenterX, rect.CenterY + 24f, 12f, _regular,
                Secondary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            return;
        }

        var rows = Math.Min(sessions.Count, IslandLayout.VisibleRows(rect));
        for (var i = 0; i < rows; i++)
        {
            var session = sessions[i];
            var row = IslandLayout.ClipRow(rect, i);
            if (i == hovered)
            {
                _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.08f));
                canvas.DrawRoundRect(ToSk(row), 10f, 10f, _fill);
            }

            var color = StateColor(session.State);
            var dot = new SKPoint(row.X + 16f, row.CenterY);
            if (session.State == AgentState.Working)
            {
                var pulse = 0.5f + 0.5f * MathF.Sin((float)time.TotalSeconds * 4f);
                _fill.Color = color.WithAlpha((byte)(alpha * 0.25f * pulse));
                canvas.DrawCircle(dot, 8f, _fill);
            }
            _fill.Color = color.WithAlpha(alpha);
            canvas.DrawCircle(dot, 4f, _fill);

            var textX = row.X + 32f;
            var detailRight = row.Right - 80f;
            if (session.CanDecide)
            {
                var allow = IslandLayout.AgentButton(row, deny: false);
                DrawPill(canvas, allow, Strings.Agents_Allow, Accent, alpha);
                DrawPill(canvas, IslandLayout.AgentButton(row, deny: true), Strings.Agents_Deny, Danger, alpha);
                detailRight = allow.X - 8f;
            }
            else
            {
                var age = Ago(DateTimeOffset.Now - session.Updated);
                DrawText(canvas, age, row.Right - 12f, row.CenterY + 4f, 11f, _regular, Secondary.WithAlpha(alpha), 60f, SKTextAlign.Right);
            }
            var projectWidth = session.CanDecide ? 96f : 130f;
            DrawText(canvas, session.Project, textX, row.CenterY + 4f, 13f, _bold, Primary.WithAlpha(alpha), projectWidth);
            DrawText(canvas, session.Detail, textX + projectWidth + 8f, row.CenterY + 4f, 12f, _regular,
                (session.State == AgentState.Waiting ? Warning : Secondary).WithAlpha(alpha), detailRight - textX - projectWidth - 8f);
        }
    }

    // A question from the agent: header, the question over two lines, options as cards, then progress and buttons.
    private void DrawAsk(SKCanvas canvas, RectF rect, string project, AgentAsk ask, AgentQuestion question, int hovered, byte alpha)
    {
        DrawText(canvas, Loc.F(Strings.Agents_AskQuestion, project), rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 130f);
        var area = IslandLayout.AskQuestion(rect);
        if (question.Header.Length > 0)
            DrawText(canvas, question.Header.ToUpperInvariant(), area.X, area.Y + 10f, 10.5f, _bold, Warning.WithAlpha(alpha), area.Width);
        DrawWrapped(canvas, question.Text, area.X, area.Y + 27f, 16f, 13f, _bold, Primary.WithAlpha(alpha), area.Width, 2);

        var count = question.Options.Count;
        for (var i = 0; i < count; i++)
        {
            var option = question.Options[i];
            var r = IslandLayout.AskOption(rect, i, count);
            var ticked = ask.Ticked.Contains(i);
            _fill.Color = ticked ? Accent.WithAlpha((byte)(alpha * 0.28f)) : new SKColor(255, 255, 255, (byte)(alpha * (hovered == i ? 0.13f : 0.07f)));
            canvas.DrawRoundRect(ToSk(r), 12f, 12f, _fill);
            if (ticked)
            {
                _stroke.Color = Accent.WithAlpha(alpha);
                _stroke.StrokeWidth = 1.5f;
                canvas.DrawRoundRect(SKRect.Inflate(ToSk(r), -0.75f, -0.75f), 11.5f, 11.5f, _stroke);
            }
            if (option.Description.Length > 0 && r.Height >= 40f)
            {
                DrawText(canvas, option.Label, r.X + 12f, r.CenterY - 2f, 12.5f, _bold, Primary.WithAlpha(alpha), r.Width - 24f);
                DrawText(canvas, option.Description, r.X + 12f, r.CenterY + 13f, 11f, _regular, Secondary.WithAlpha(alpha), r.Width - 24f);
            }
            else
            {
                DrawText(canvas, option.Label, r.X + 12f, r.CenterY + 4.5f, 12.5f, _bold, Primary.WithAlpha(alpha), r.Width - 24f);
            }
        }

        var terminal = IslandLayout.AskButton(rect, terminal: true);
        var next = IslandLayout.AskButton(rect, terminal: false);
        DrawPill(canvas, terminal, Strings.Agents_AskTerminal, hovered == 101 ? Primary : Secondary, alpha);
        if (question.MultiSelect)
            DrawPill(canvas, next, Strings.Agents_AskNext, Accent, ask.Ticked.Count > 0 ? alpha : (byte)(alpha * 0.45f));

        var notes = new List<string>(2);
        if (ask.Questions.Count > 1)
            notes.Add(Loc.F(Strings.Agents_AskProgress, ask.Answered.Count + 1, ask.Questions.Count));
        if (question.MultiSelect)
            notes.Add(Strings.Agents_AskPickSome);
        var footerRight = question.MultiSelect ? next.X : terminal.X;
        DrawText(canvas, string.Join(" · ", notes), rect.X + 20f, terminal.CenterY + 4f, 11f, _regular, Secondary.WithAlpha(alpha), footerRight - rect.X - 30f);
    }

    // Greedy word wrap; the last allowed line is ellipsized.
    private void DrawWrapped(SKCanvas canvas, string text, float x, float baseline, float lineHeight, float size, SKTypeface typeface, SKColor color, float maxWidth, int maxLines)
    {
        var face = CoverageTypeface(text, typeface);
        using var font = new SKFont(face, size);
        var words = text.ReplaceLineEndings(" ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = "";
        var lines = 0;
        for (var i = 0; i < words.Length; i++)
        {
            var candidate = line.Length == 0 ? words[i] : line + " " + words[i];
            if (line.Length > 0 && font.MeasureText(candidate) > maxWidth)
            {
                if (lines == maxLines - 1)
                {
                    DrawText(canvas, string.Join(' ', words[(i - CountWords(line))..]), x, baseline + lines * lineHeight, size, typeface, color, maxWidth);
                    return;
                }
                DrawText(canvas, line, x, baseline + lines * lineHeight, size, typeface, color, maxWidth);
                lines++;
                line = words[i];
            }
            else
            {
                line = candidate;
            }
        }
        DrawText(canvas, line, x, baseline + lines * lineHeight, size, typeface, color, maxWidth);
    }

    private static int CountWords(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private void DrawAgentCompact(SKCanvas canvas, RectF rect, AgentSession session, float alpha, TimeSpan time, bool makeRoomForDots)
    {
        var a = (byte)(255 * alpha);
        var color = StateColor(session.State);
        var center = new SKPoint(rect.X + rect.Height / 2f + 2f, rect.CenterY);

        // A short arc spinning around a dot: busy, without the noise of a full spinner.
        _fill.Color = color.WithAlpha(a);
        canvas.DrawCircle(center, 3f, _fill);
        _stroke.Color = color.WithAlpha(a);
        _stroke.StrokeWidth = 2f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        var start = (float)(time.TotalSeconds * 300 % 360);
        canvas.DrawArc(SKRect.Create(center.X - 8f, center.Y - 8f, 16f, 16f), start, 100f, false, _stroke);

        var textX = center.X + 16f;
        var right = rect.Right - (makeRoomForDots ? 40f : 16f);
        DrawText(canvas, session.Project, textX, rect.CenterY + 4.5f, 12f, _bold, Primary.WithAlpha(a), 100f);
        DrawText(canvas, session.Detail, right, rect.CenterY + 4.5f, 12f, _regular, Secondary.WithAlpha(a), right - textX - 108f, SKTextAlign.Right);
    }

    // A prompt chevron with a cursor bar: reads as "terminal agent" at 14 px.
    private void DrawAgentGlyph(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.7f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        _stroke.StrokeJoin = SKStrokeJoin.Round;
        using var builder = new SKPathBuilder();
        builder.MoveTo(r.X + r.Width * 0.12f, r.Y + r.Height * 0.25f);
        builder.LineTo(r.X + r.Width * 0.45f, r.CenterY);
        builder.LineTo(r.X + r.Width * 0.12f, r.Y + r.Height * 0.75f);
        using var chevron = builder.Detach();
        canvas.DrawPath(chevron, _stroke);
        canvas.DrawLine(r.X + r.Width * 0.55f, r.Y + r.Height * 0.78f, r.Right - r.Width * 0.08f, r.Y + r.Height * 0.78f, _stroke);
    }

    private void DrawPill(SKCanvas canvas, RectF r, string text, SKColor color, byte alpha)
    {
        _fill.Color = color.WithAlpha((byte)(alpha * 0.22f));
        canvas.DrawRoundRect(ToSk(r), r.Height / 2f, r.Height / 2f, _fill);
        DrawText(canvas, text, r.CenterX, r.CenterY + 4f, 11.5f, _bold, color.WithAlpha(alpha), r.Width - 8f, SKTextAlign.Center);
    }

    private static string Ago(TimeSpan span) => Islet.Core.Notifications.NotificationFeed.Ago(span);
}
