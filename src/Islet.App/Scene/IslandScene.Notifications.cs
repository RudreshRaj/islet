using Islet.Core.Geometry;
using Islet.Core.Island;
using Islet.Core.Notifications;
using SkiaSharp;

namespace Islet.App.Scene;

internal sealed partial class IslandScene
{
    private static readonly SKColor[] InitialColors =
    [
        new(0x5C, 0x6B, 0xFF), new(0x2E, 0xB8, 0x72), new(0xFF, 0x8A, 0x3D), new(0xE0, 0x4F, 0x8F), new(0x3D, 0xA5, 0xE0),
    ];

    private readonly Dictionary<string, SKImage?> _appIcons = [];

    private void DrawNotifications(SKCanvas canvas, RectF rect, PanelView view, byte alpha)
    {
        DrawText(canvas, Strings.Notifications_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 140f);
        var groups = view.Notifications;
        if (groups.Count == 0)
        {
            var (headline, hint) = view.NotificationsAvailable
                ? (Strings.Notifications_Empty, Strings.Notifications_EmptyHint)
                : (Strings.Notifications_NeedPackage, Strings.Notifications_NeedPackageHint);
            DrawText(canvas, headline, rect.CenterX, rect.CenterY + 2f, 14f, _bold, Primary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            DrawText(canvas, hint, rect.CenterX, rect.CenterY + 24f, 12f, _regular, Secondary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
            return;
        }

        var rows = IslandLayout.NotificationRows(rect);
        var now = DateTimeOffset.Now;
        for (var row = 0; row < rows; row++)
        {
            var index = view.Scroll + row;
            if (index >= groups.Count)
                break;
            var group = groups[index];
            var r = IslandLayout.NotificationRow(rect, row);
            _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * (view.Hovered == index ? 0.11f : 0.06f)));
            canvas.DrawRoundRect(ToSk(r), 14f, 14f, _fill);

            var icon = new RectF(r.X + 10f, r.CenterY - 17f, 34f, 34f);
            DrawAppIcon(canvas, icon, group, view.NotificationIcon(group.AppId), alpha);

            var textX = icon.Right + 12f;
            var right = r.Right - 12f;
            var first = group.Latest.Title.Length > 0 ? group.Latest.Title : group.App;
            var second = group.Latest.Body.Length > 0 ? group.Latest.Body : group.App;
            DrawText(canvas, NotificationFeed.Ago(now - group.Latest.Time), right, r.Y + 21f, 11f, _regular, Secondary.WithAlpha(alpha), 40f, SKTextAlign.Right);
            if (group.More > 0)
                DrawText(canvas, $"+{group.More}", right, r.Y + 40f, 11f, _bold, Warning.WithAlpha(alpha), 40f, SKTextAlign.Right);
            DrawText(canvas, first, textX, r.Y + 22f, 13f, _bold, Primary.WithAlpha(alpha), right - 44f - textX);
            DrawText(canvas, second, textX, r.Y + 40f, 12f, _regular, Secondary.WithAlpha(alpha), right - 44f - textX);
        }

        var shown = Math.Min(rows, groups.Count - view.Scroll);
        var summary = groups.Count > rows ? Loc.F(Strings.Notifications_Range, view.Scroll + 1, view.Scroll + shown, groups.Count) : groups.Count == 1 ? Strings.Notifications_OneApp : Loc.F(Strings.Notifications_Apps, groups.Count);
        var clear = IslandLayout.NotificationsClear(rect);
        DrawText(canvas, summary, clear.X - 14f, clear.CenterY + 4f, 11f, _regular, Secondary.WithAlpha(alpha), rect.Width / 2f, SKTextAlign.Right);
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.09f));
        canvas.DrawRoundRect(ToSk(clear), 13f, 13f, _fill);
        DrawText(canvas, Strings.Notifications_ClearAll, clear.CenterX, clear.CenterY + 4f, 11.5f, _bold, Primary.WithAlpha(alpha), clear.Width - 6f, SKTextAlign.Center);
    }

    private void DrawAppIcon(SKCanvas canvas, RectF r, NotificationGroup group, byte[]? bytes, byte alpha)
    {
        var bounds = ToSk(r);
        if (!_appIcons.TryGetValue(group.AppId, out var image) && bytes is not null)
            _appIcons[group.AppId] = image = SKImage.FromEncodedData(bytes);

        canvas.Save();
        canvas.ClipRoundRect(new SKRoundRect(bounds, 9f), SKClipOperation.Intersect, true);
        if (image is not null)
        {
            _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.08f));
            canvas.DrawRect(bounds, _fill);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(alpha) };
            var inset = SKRect.Inflate(bounds, -3f, -3f);
            canvas.DrawImage(image, inset, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        }
        else
        {
            var color = InitialColors[(int)((uint)group.App.GetHashCode() % InitialColors.Length)];
            _fill.Color = color.WithAlpha(alpha);
            canvas.DrawRect(bounds, _fill);
            var initial = group.App.Length > 0 ? group.App[..1].ToUpperInvariant() : "?";
            DrawText(canvas, initial, r.CenterX, r.CenterY + 5.5f, 15f, _bold, SKColors.White.WithAlpha(alpha), r.Width, SKTextAlign.Center);
        }
        canvas.Restore();
    }
}
