using System.Globalization;
using Islet.Core.Geometry;
using Islet.Core.Island;
using Islet.Core.Notes;
using SkiaSharp;

namespace Islet.App.Scene;

internal sealed partial class IslandScene
{
    private void DrawNotes(SKCanvas canvas, RectF rect, PanelView view, TimeSpan time, byte alpha)
    {
        DrawText(canvas, Strings.Notes_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 110f);

        var input = IslandLayout.NoteInput(rect);
        var typing = view.NoteDraft is not null;
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * (typing ? 0.14f : view.InputHovered ? 0.1f : 0.07f)));
        canvas.DrawRoundRect(ToSk(input), 11f, 11f, _fill);
        var textX = input.X + 14f;
        var baseline = input.CenterY + 4.5f;
        if (view.NoteDraft is { Length: > 0 } draft)
        {
            var width = DrawFieldText(canvas, draft, textX, baseline, input.Width - 28f, alpha);
            DrawCaret(canvas, textX + width, input, time, alpha);
        }
        else
        {
            if (typing)
                DrawCaret(canvas, textX, input, time, alpha);
            var hint = typing ? Strings.Notes_TypingHint : Strings.Notes_Placeholder;
            DrawText(canvas, hint, textX + (typing ? 6f : 0f), baseline, 12.5f, _regular, Secondary.WithAlpha(alpha), input.Width - 28f);
        }

        var notes = view.Notes.Notes;
        if (notes.Count == 0)
        {
            DrawText(canvas, typing ? Strings.Notes_SaveHint : Strings.Notes_EmptyHint, rect.CenterX, input.Bottom + 44f, 12f, _regular,
                Secondary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            return;
        }

        var now = DateTimeOffset.Now;
        var rows = IslandLayout.NoteRows(rect);
        for (var i = 0; i < rows && view.Scroll + i < notes.Count; i++)
        {
            var index = view.Scroll + i;
            var note = notes[index];
            var row = IslandLayout.NoteRow(rect, i);
            var hovered = index == view.Hovered;
            if (hovered)
            {
                _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.08f));
                canvas.DrawRoundRect(ToSk(row), 10f, 10f, _fill);
            }

            var done = IslandLayout.NoteDone(row);
            _stroke.Color = (hovered ? Accent : Secondary).WithAlpha(alpha);
            _stroke.StrokeWidth = 1.5f;
            _stroke.StrokeCap = SKStrokeCap.Round;
            canvas.DrawCircle(done.CenterX, done.CenterY, done.Width / 2f - 1f, _stroke);
            if (hovered)
            {
                canvas.DrawLine(done.X + 5f, done.CenterY, done.X + 8f, done.CenterY + 3f, _stroke);
                canvas.DrawLine(done.X + 8f, done.CenterY + 3f, done.Right - 4.5f, done.Y + 5.5f, _stroke);
            }

            var when = When(note, now);
            var right = row.Right - 12f;
            var whenWidth = when.Length > 0 ? 100f : 0f;
            if (when.Length > 0)
                DrawText(canvas, when, right, row.CenterY + 4f, 11.5f, _bold, (note.Reminded ? Secondary : Warning).WithAlpha(alpha), whenWidth, SKTextAlign.Right);
            DrawText(canvas, note.Text, done.Right + 12f, row.CenterY + 4.5f, 13f, _regular, Primary.WithAlpha(alpha), right - whenWidth - done.Right - 12f);
        }
    }

    private static string When(Note note, DateTimeOffset now)
    {
        if (note.RemindAt is not { } at)
            return "";
        if (note.Reminded)
            return Strings.Notes_Reminded;
        var left = at - now;
        if (left < TimeSpan.FromHours(1))
            return Loc.F(Strings.Notes_InMinutes, Math.Max(1, (int)Math.Ceiling(left.TotalMinutes)));
        var clock = at.ToString("t", CultureInfo.CurrentCulture);
        return at.Date == now.Date ? clock : at.Date == now.Date.AddDays(1) ? Loc.F(Strings.Notes_Tomorrow, clock) : $"{at:ddd} {clock}";
    }

    private void DrawCaret(SKCanvas canvas, float x, RectF field, TimeSpan time, byte alpha)
    {
        if ((int)(time.TotalMilliseconds / 530) % 2 == 1)
            return;
        _fill.Color = Primary.WithAlpha(alpha);
        canvas.DrawRect(SKRect.Create(x + 1f, field.CenterY - 8f, 1.5f, 16f), _fill);
    }

    // Typed text keeps its end in view: when it is too long the start is dropped instead of the end.
    // Returns the drawn width, for the caret.
    private float DrawFieldText(SKCanvas canvas, string text, float x, float baseline, float maxWidth, byte alpha)
    {
        using var font = new SKFont(CoverageTypeface(text, _regular), 13f) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
        var shown = text;
        for (var start = 1; start < text.Length && font.MeasureText(shown) > maxWidth; start++)
            shown = string.Concat("…", text.AsSpan(start));
        DrawText(canvas, shown, x, baseline, 13f, _regular, Primary.WithAlpha(alpha), maxWidth + 20f);
        return font.MeasureText(shown);
    }

    private void DrawNotesGlyph(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.5f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        canvas.DrawRoundRect(SKRect.Create(r.X + 1f, r.Y, r.Width - 2f, r.Height), 2.5f, 2.5f, _stroke);
        canvas.DrawLine(r.X + 4f, r.Y + 4.5f, r.Right - 4f, r.Y + 4.5f, _stroke);
        canvas.DrawLine(r.X + 4f, r.CenterY, r.Right - 4f, r.CenterY, _stroke);
        canvas.DrawLine(r.X + 4f, r.Bottom - 4.5f, r.CenterX + 1f, r.Bottom - 4.5f, _stroke);
    }
}
