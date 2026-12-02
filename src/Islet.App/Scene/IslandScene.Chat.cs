using Islet.Core.Geometry;
using Islet.Core.Island;
using Islet.Core.Notifications;
using Islet.Core.Streams;
using SkiaSharp;

namespace Islet.App.Scene;

internal sealed partial class IslandScene
{
    private static readonly SKColor TwitchColor = new(0xA9, 0x70, 0xFF);
    private static readonly SKColor YouTubeColor = new(0xFF, 0x4E, 0x45);
    private static readonly TimeSpan TickerWindow = TimeSpan.FromSeconds(20);

    private void DrawChat(SKCanvas canvas, RectF rect, PanelView view, byte alpha)
    {
        DrawText(canvas, Strings.Chat_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 70f);
        var messages = view.Chat.Messages;
        var status = IslandLayout.ChatStatus(rect);
        if (messages.Count == 0)
        {
            DrawText(canvas, Strings.Chat_Waiting, rect.CenterX, rect.CenterY + 2f, 14f, _bold, Primary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            DrawText(canvas, view.ChatStatus.Length > 0 ? view.ChatStatus : Strings.Chat_Connecting, rect.CenterX, rect.CenterY + 24f, 12f, _regular, Secondary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            return;
        }

        var rows = IslandLayout.ChatRows(rect);
        var end = messages.Count - Math.Clamp(view.Scroll, 0, messages.Count);
        var start = Math.Max(0, end - rows);
        var showSource = messages.Any(m => m.Source != messages[0].Source);
        var now = DateTimeOffset.Now;
        for (var i = start; i < end; i++)
        {
            var message = messages[i];
            var r = IslandLayout.ChatRow(rect, rows - (end - i));
            var x = r.X + 8f;
            if (showSource)
            {
                _fill.Color = (message.Source == ChatSource.Twitch ? TwitchColor : YouTubeColor).WithAlpha(alpha);
                canvas.DrawCircle(x + 3f, r.Y + 10f, 3f, _fill);
                x += 12f;
            }
            var right = r.Right - 8f;
            DrawText(canvas, NotificationFeed.Ago(now - message.Time), right, r.Y + 14f, 10.5f, _regular, Secondary.WithAlpha(alpha), 34f, SKTextAlign.Right);
            DrawText(canvas, message.Author, x, r.Y + 14f, 12f, _bold, NameColor(message).WithAlpha(alpha), right - 40f - x);
            DrawText(canvas, message.Text, r.X + 8f, r.Y + 30f, 12.5f, _regular, Primary.WithAlpha(alpha), r.Width - 16f);
        }

        var footer = view.Scroll > 0 ? Strings.Chat_ScrolledBack : view.ChatStatus;
        DrawText(canvas, footer, status.X, status.Bottom - 6f, 11f, _regular, Secondary.WithAlpha(alpha), status.Width);
    }

    private static ChatMessage? ChatTicker(PanelView view) => view.Chat.Recent(DateTimeOffset.Now, TickerWindow);

    private void DrawChatCompact(SKCanvas canvas, RectF rect, PanelView view, float alpha, bool makeRoomForDots)
    {
        var a = (byte)(255 * alpha);
        var icon = new RectF(rect.X + 13f, rect.CenterY - 7f, 14f, 14f);
        DrawChatGlyph(canvas, icon, (view.Chat.Latest?.Source == ChatSource.YouTube ? YouTubeColor : TwitchColor).WithAlpha(a));
        var left = icon.Right + 10f;
        var right = rect.Right - (makeRoomForDots ? 40f : 16f);
        if (ChatTicker(view) is { } message)
            DrawChatLine(canvas, message, left, right, rect.CenterY + 4.5f, alpha);
        else
            DrawText(canvas, view.ChatStatus.Length > 0 ? view.ChatStatus : Strings.Chat_Live, left, rect.CenterY + 4.5f, 12f, _regular, Secondary.WithAlpha(a), right - left);
    }

    // "Author  message" on one line: the name in its chat colour, the message filling what is left.
    private void DrawChatLine(SKCanvas canvas, ChatMessage message, float left, float right, float baseline, float alpha)
    {
        var a = (byte)(255 * alpha);
        var width = right - left;
        var nameWidth = Math.Min(TextWidth(message.Author, 11.5f, _bold), width * 0.4f);
        DrawText(canvas, message.Author, left, baseline, 11.5f, _bold, NameColor(message).WithAlpha(a), nameWidth);
        DrawText(canvas, message.Text, left + nameWidth + 6f, baseline, 11.5f, _regular, Primary.WithAlpha((byte)(235 * alpha)), width - nameWidth - 6f);
    }

    private float TextWidth(string text, float size, SKTypeface typeface)
    {
        using var font = new SKFont(CoverageTypeface(text, typeface), size);
        return font.MeasureText(text);
    }

    // Twitch names carry the colour the viewer picked, often too dark for the glass; keep the hue, lift the lightness.
    private static SKColor NameColor(ChatMessage message)
    {
        if (message.Color is { } hex && SKColor.TryParse(hex, out var color))
            return Brighten(color);
        return InitialColors[(int)((uint)message.Author.GetHashCode() % InitialColors.Length)];
    }

    // A rounded speech bubble with a tail at the bottom left.
    private void DrawChatGlyph(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.6f;
        _stroke.StrokeJoin = SKStrokeJoin.Round;
        _stroke.StrokeCap = SKStrokeCap.Round;
        using var builder = new SKPathBuilder();
        builder.AddRoundRect(new SKRoundRect(SKRect.Create(r.X + 0.5f, r.Y + 1f, r.Width - 1f, r.Height - 5f), 4f));
        builder.MoveTo(r.X + 4f, r.Bottom - 4f);
        builder.LineTo(r.X + 3f, r.Bottom);
        builder.LineTo(r.X + 8f, r.Bottom - 4f);
        using var path = builder.Detach();
        canvas.DrawPath(path, _stroke);
    }
}
