using Islet.Core.Clipboard;
using Islet.Core.Controls;
using Islet.Core.Geometry;
using Islet.Core.Island;
using SkiaSharp;

namespace Islet.App.Scene;

// Everything the focus timer views draw: the timer, the clock it runs on, the preset chips for the current phase,
// today's totals, minutes per day for the last week, and the task line while it is being typed.
internal sealed record FocusView(Islet.Core.Widgets.FocusTimer Timer, DateTimeOffset Now, int[] Presets, int TodayMinutes, int TodaySessions, int[] Week, string? TaskDraft);

internal sealed record PanelView(ClipboardHistory Clipboard, FileShelf Shelf, ControlsState Controls, Islet.Core.Stats.SystemStats Stats, Islet.Core.Agents.AgentSessions Agents, FocusView Focus, Islet.Core.Widgets.WeatherNow? Weather, Services.NextEvent? NextEvent, Services.FpsReading? Fps, Services.FpsStatus FpsStatus, IReadOnlyList<Islet.Core.Notifications.NotificationGroup> Notifications, Func<string, byte[]?> NotificationIcon, bool NotificationsAvailable, int Scroll, int Selected, int Hovered, bool KeyboardHints, IReadOnlyList<int> ClipMatches, string ClipQuery, Islet.Core.Notes.NoteBook Notes, string? NoteDraft, bool InputHovered, Services.CallView Call, Islet.Core.Streams.ChatLog Chat, string ChatStatus, int ShelfMenu);

internal sealed partial class IslandScene
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"];
    private static readonly SKColor Link = new(10, 132, 255);

    private readonly Dictionary<string, SKImage?> _thumbnails = [];

    private void DrawTabs(SKCanvas canvas, RectF rect, IslandPanel active, bool chat, byte alpha)
    {
        foreach (var panel in IslandLayout.Tabs(chat))
        {
            var tab = IslandLayout.Tab(rect, panel, chat);
            if (panel == active)
            {
                _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.16f));
                canvas.DrawRoundRect(ToSk(tab), 8f, 8f, _fill);
            }
            var color = (panel == active ? Primary : Secondary).WithAlpha(alpha);
            var icon = new RectF(tab.CenterX - 7f, tab.CenterY - 7f, 14f, 14f);
            switch (panel)
            {
                case IslandPanel.Media:
                    _fill.Color = color;
                    DrawNote(canvas, new RectF(tab.CenterX - 12f, tab.CenterY - 12f, 24f, 24f));
                    break;
                case IslandPanel.Clipboard:
                    _stroke.Color = color;
                    _stroke.StrokeWidth = 1.5f;
                    canvas.DrawRoundRect(SKRect.Create(icon.X + 1f, icon.Y + 1f, icon.Width - 2f, icon.Height - 1f), 2.5f, 2.5f, _stroke);
                    _fill.Color = color;
                    canvas.DrawRoundRect(SKRect.Create(icon.CenterX - 3.5f, icon.Y - 0.5f, 7f, 3.5f), 1.2f, 1.2f, _fill);
                    break;
                case IslandPanel.Shelf:
                    _stroke.Color = color;
                    _stroke.StrokeWidth = 1.5f;
                    canvas.DrawRoundRect(SKRect.Create(icon.X, icon.Y + 5f, icon.Width, icon.Height - 5f), 2.5f, 2.5f, _stroke);
                    canvas.DrawLine(icon.X + 2f, icon.Y + 2f, icon.Right - 2f, icon.Y + 2f, _stroke);
                    break;
                case IslandPanel.Controls:
                    _stroke.Color = color;
                    _stroke.StrokeWidth = 1.5f;
                    _fill.Color = color;
                    canvas.DrawLine(icon.X, icon.Y + 4f, icon.Right, icon.Y + 4f, _stroke);
                    canvas.DrawLine(icon.X, icon.Bottom - 4f, icon.Right, icon.Bottom - 4f, _stroke);
                    canvas.DrawCircle(icon.X + 4.5f, icon.Y + 4f, 2.6f, _fill);
                    canvas.DrawCircle(icon.Right - 4.5f, icon.Bottom - 4f, 2.6f, _fill);
                    break;
                case IslandPanel.Agents:
                    DrawAgentGlyph(canvas, icon, color);
                    break;
                case IslandPanel.Today:
                    DrawClockGlyph(canvas, icon, color);
                    break;
                case IslandPanel.Notifications:
                    DrawBell(canvas, icon, color);
                    break;
                case IslandPanel.Notes:
                    DrawNotesGlyph(canvas, icon, color);
                    break;
                case IslandPanel.Call:
                    DrawCameraGlyph(canvas, icon, color);
                    break;
                case IslandPanel.Chat:
                    DrawChatGlyph(canvas, icon, color);
                    break;
                case IslandPanel.Stats:
                    {
                        _stroke.Color = color;
                        _stroke.StrokeWidth = 1.6f;
                        _stroke.StrokeCap = SKStrokeCap.Round;
                        _stroke.StrokeJoin = SKStrokeJoin.Round;
                        using var line = new SKPathBuilder();
                        line.MoveTo(icon.X, icon.Bottom - 3f);
                        line.LineTo(icon.X + 4f, icon.CenterY);
                        line.LineTo(icon.X + 8f, icon.Bottom - 5f);
                        line.LineTo(icon.Right, icon.Y + 1f);
                        using var shape = line.Detach();
                        canvas.DrawPath(shape, _stroke);
                        break;
                    }
            }
        }
    }

    private void DrawClipboard(SKCanvas canvas, RectF rect, PanelView view, byte alpha)
    {
        DrawText(canvas, Strings.Clipboard_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 160f);
        var all = view.Clipboard.Items;
        var matches = view.ClipMatches;
        if (view.KeyboardHints)
            DrawClipSearch(canvas, rect, view, matches.Count, alpha);
        if (matches.Count == 0)
        {
            var empty = all.Count == 0 ? Strings.Clipboard_Empty : Loc.F(Strings.Clipboard_NoMatch, view.ClipQuery);
            DrawText(canvas, empty, rect.CenterX, rect.CenterY + 10f, 13f, _regular, Secondary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            return;
        }

        var visible = IslandLayout.VisibleRows(rect);
        var now = DateTimeOffset.Now;
        for (var i = 0; i < visible && view.Scroll + i < matches.Count; i++)
        {
            var index = view.Scroll + i;
            var item = all[matches[index]];
            var row = IslandLayout.ClipRow(rect, i);
            if (index == view.Selected || index == view.Hovered)
            {
                _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * (index == view.Selected ? 0.16f : 0.08f)));
                canvas.DrawRoundRect(ToSk(row), 10f, 10f, _fill);
            }

            var glyph = new RectF(row.X + 8f, row.Y + (row.Height - 24f) / 2f, 24f, 24f);
            DrawClipGlyph(canvas, glyph, item, alpha);

            var pin = IslandLayout.ClipPin(row);
            var age = Age(now - item.CopiedAt);
            DrawText(canvas, item.Preview, glyph.Right + 10f, row.CenterY + 4.5f, 13f, _regular, Primary.WithAlpha(alpha), pin.X - glyph.Right - 52f);
            DrawText(canvas, age, pin.X - 6f, row.CenterY + 4f, 11f, _regular, Secondary.WithAlpha(alpha), 40f, SKTextAlign.Right);
            if (item.Pinned || index == view.Hovered)
                DrawPin(canvas, pin, item.Pinned, alpha);
        }

        if (matches.Count > visible)
        {
            var trackTop = IslandLayout.ClipRow(rect, 0).Y;
            var trackHeight = visible * IslandLayout.RowHeight - 4f;
            var thumb = trackHeight * visible / matches.Count;
            var offset = (trackHeight - thumb) * view.Scroll / Math.Max(1, matches.Count - visible);
            _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.25f));
            canvas.DrawRoundRect(SKRect.Create(rect.Right - 7f, trackTop + offset, 3f, thumb), 1.5f, 1.5f, _fill);
        }
    }

    // Opened from the keyboard, the bottom line doubles as the search field: typing filters the list.
    private void DrawClipSearch(SKCanvas canvas, RectF rect, PanelView view, int matches, byte alpha)
    {
        if (view.ClipQuery.Length == 0)
        {
            DrawText(canvas, Strings.Clipboard_KeysHint, rect.CenterX, rect.Bottom - 12f, 11f, _regular,
                Secondary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            return;
        }
        var field = new RectF(rect.X + 14f, rect.Bottom - 30f, rect.Width - 28f, 24f);
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.12f));
        canvas.DrawRoundRect(ToSk(field), 12f, 12f, _fill);
        var count = matches == 1 ? Strings.Clipboard_OneMatch : Loc.F(Strings.Clipboard_Matches, matches);
        DrawText(canvas, count, field.Right - 12f, field.CenterY + 4f, 11f, _regular, Secondary.WithAlpha(alpha), 150f, SKTextAlign.Right);
        DrawSearchGlyph(canvas, new RectF(field.X + 10f, field.CenterY - 6f, 12f, 12f), Secondary.WithAlpha(alpha));
        DrawFieldText(canvas, view.ClipQuery, field.X + 30f, field.CenterY + 4.5f, field.Width - 30f - 160f, alpha);
    }

    private void DrawSearchGlyph(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.6f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        canvas.DrawCircle(r.X + 5f, r.Y + 5f, 4.2f, _stroke);
        canvas.DrawLine(r.X + 8.2f, r.Y + 8.2f, r.Right, r.Bottom, _stroke);
    }

    private void DrawClipGlyph(SKCanvas canvas, RectF r, ClipItem item, byte alpha)
    {
        var box = new SKRoundRect(ToSk(r), 7f);
        switch (item.Kind)
        {
            case ClipKind.Colour when SKColor.TryParse(item.Text.Trim(), out var colour):
                _fill.Color = colour.WithAlpha((byte)(colour.Alpha * alpha / 255));
                canvas.DrawRoundRect(box, _fill);
                _stroke.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.3f));
                _stroke.StrokeWidth = 1f;
                canvas.DrawRoundRect(box, _stroke);
                return;
            case ClipKind.Image when item.Image is { } png && Thumbnail(item.Key, () => png) is { } image:
                canvas.Save();
                canvas.ClipRoundRect(box, SKClipOperation.Intersect, true);
                var side = Math.Min(image.Width, image.Height);
                using (var paint = new SKPaint { Color = SKColors.White.WithAlpha(alpha) })
                    canvas.DrawImage(image, SKRect.Create((image.Width - side) / 2f, (image.Height - side) / 2f, side, side), ToSk(r), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
                canvas.Restore();
                return;
        }

        var (label, tint) = item.Kind switch
        {
            ClipKind.Link => ("↗", Link),
            ClipKind.Path => ("\\", Warning),
            ClipKind.Code => ("</>", Accent),
            ClipKind.Files => ("▤", Warning),
            ClipKind.Colour => ("#", Secondary),
            _ => ("Aa", Secondary),
        };
        _fill.Color = tint.WithAlpha((byte)(alpha * 0.22f));
        canvas.DrawRoundRect(box, _fill);
        DrawText(canvas, label, r.CenterX, r.CenterY + 4f, label.Length > 2 ? 9f : 11f, _bold, tint.WithAlpha(alpha), r.Width, SKTextAlign.Center);
    }

    private void DrawPin(SKCanvas canvas, RectF r, bool pinned, byte alpha)
    {
        var cx = r.CenterX;
        var cy = r.CenterY;
        Span<SKPoint> points = stackalloc SKPoint[10];
        for (var i = 0; i < 10; i++)
        {
            var radius = i % 2 == 0 ? 7f : 3f;
            var (sin, cos) = MathF.SinCos(-MathF.PI / 2f + i * MathF.PI / 5f);
            points[i] = new SKPoint(cx + cos * radius, cy + sin * radius);
        }
        using var star = Polygon(points);
        if (pinned)
        {
            _fill.Color = new SKColor(255, 214, 10, alpha);
            canvas.DrawPath(star, _fill);
        }
        else
        {
            _stroke.Color = Secondary.WithAlpha(alpha);
            _stroke.StrokeWidth = 1.2f;
            canvas.DrawPath(star, _stroke);
        }
    }

    private void DrawShelf(SKCanvas canvas, RectF rect, PanelView view, byte alpha)
    {
        var files = view.Shelf.Files;
        DrawText(canvas, files.Count == 0 ? Strings.Shelf_Title : Loc.F(Strings.Shelf_TitleCount, files.Count), rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 180f);

        if (files.Count == 0)
        {
            var zone = SKRect.Create(rect.X + 18f, rect.Y + 48f, rect.Width - 36f, rect.Height - 66f);
            using var dash = SKPathEffect.CreateDash([6f, 5f], 0f);
            _stroke.PathEffect = dash;
            _stroke.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.35f));
            _stroke.StrokeWidth = 1.5f;
            canvas.DrawRoundRect(zone, 16f, 16f, _stroke);
            _stroke.PathEffect = null;
            DrawText(canvas, Strings.Shelf_Empty, zone.MidX, zone.MidY + 5f, 13f, _regular, Secondary.WithAlpha(alpha), zone.Width - 24f, SKTextAlign.Center);
            return;
        }

        var capacity = Math.Min(files.Count, IslandLayout.ShelfCapacity(rect));
        for (var i = 0; i < capacity; i++)
        {
            var tile = IslandLayout.ShelfTile(rect, i);
            if (i == view.Hovered)
            {
                _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.08f));
                canvas.DrawRoundRect(SKRect.Inflate(ToSk(tile), -3f, -2f), 10f, 10f, _fill);
            }
            var icon = new RectF(tile.CenterX - 22f, tile.Y + 8f, 44f, 44f);
            DrawFileIcon(canvas, icon, files[i], alpha);
            DrawText(canvas, Path.GetFileName(files[i]), tile.CenterX, tile.Y + 70f, 11f, _regular, Primary.WithAlpha(alpha), tile.Width - 8f, SKTextAlign.Center);
        }

        if ((uint)view.ShelfMenu < (uint)capacity)
        {
            var tile = IslandLayout.ShelfTile(rect, view.ShelfMenu);
            _fill.Color = new SKColor(18, 18, 22, (byte)(alpha * 0.92f));
            canvas.DrawRoundRect(SKRect.Inflate(ToSk(tile), -3f, -2f), 10f, 10f, _fill);
            DrawPill(canvas, IslandLayout.ShelfMenuButton(tile, remove: false), Strings.Shelf_Share, Accent, alpha);
            DrawPill(canvas, IslandLayout.ShelfMenuButton(tile, remove: true), Strings.Shelf_Remove, Danger, alpha);
        }

        DrawButton(canvas, IslandLayout.ShelfButton(rect, clear: false), Strings.Shelf_CopyAll, alpha);
        DrawButton(canvas, IslandLayout.ShelfButton(rect, clear: true), Strings.Shelf_Clear, alpha);
    }

    private void DrawFileIcon(SKCanvas canvas, RectF r, string path, byte alpha)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (ImageExtensions.Contains(extension) && Thumbnail(path, () => File.Exists(path) ? File.ReadAllBytes(path) : null) is { } image)
        {
            canvas.Save();
            canvas.ClipRoundRect(new SKRoundRect(ToSk(r), 8f), SKClipOperation.Intersect, true);
            var side = Math.Min(image.Width, image.Height);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(alpha) };
            canvas.DrawImage(image, SKRect.Create((image.Width - side) / 2f, (image.Height - side) / 2f, side, side), ToSk(r), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            canvas.Restore();
            return;
        }

        var isFolder = Directory.Exists(path);
        var page = SKRect.Create(r.X + 7f, r.Y + 2f, r.Width - 14f, r.Height - 4f);
        _fill.Color = (isFolder ? Warning : new SKColor(235, 235, 240)).WithAlpha((byte)(alpha * 0.9f));
        canvas.DrawRoundRect(page, 5f, 5f, _fill);
        var label = isFolder ? "" : extension.TrimStart('.').ToUpperInvariant();
        if (label.Length > 0)
            DrawText(canvas, label.Length > 4 ? label[..4] : label, page.MidX, page.Bottom - 8f, 9f, _bold, new SKColor(60, 60, 68, alpha), page.Width - 4f, SKTextAlign.Center);
    }

    private void DrawButton(SKCanvas canvas, RectF r, string text, byte alpha)
    {
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.14f));
        canvas.DrawRoundRect(ToSk(r), r.Height / 2f, r.Height / 2f, _fill);
        DrawText(canvas, text, r.CenterX, r.CenterY + 4.5f, 12f, _bold, Primary.WithAlpha(alpha), r.Width - 12f, SKTextAlign.Center);
    }

    // Decoded once and downscaled, so a large screenshot on the clipboard doesn't cost GPU memory every frame.
    private SKImage? Thumbnail(string key, Func<byte[]?> load)
    {
        if (_thumbnails.TryGetValue(key, out var cached))
            return cached;
        if (_thumbnails.Count > 64)
        {
            foreach (var image in _thumbnails.Values)
                image?.Dispose();
            _thumbnails.Clear();
        }

        SKImage? thumbnail = null;
        try
        {
            if (load() is { } bytes)
            {
                using var bitmap = SKBitmap.Decode(bytes);
                if (bitmap is not null)
                {
                    var scale = 96f / Math.Max(bitmap.Width, bitmap.Height);
                    using var resized = scale < 1f
                        ? bitmap.Resize(new SKImageInfo(Math.Max(1, (int)(bitmap.Width * scale)), Math.Max(1, (int)(bitmap.Height * scale))), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None))
                        : bitmap.Copy();
                    thumbnail = SKImage.FromBitmap(resized);
                }
            }
        }
        catch (IOException)
        {
            // File moved or locked; show the generic icon.
        }
        return _thumbnails[key] = thumbnail;
    }

    private static string Age(TimeSpan age) => Islet.Core.Notifications.NotificationFeed.Ago(age);
}
