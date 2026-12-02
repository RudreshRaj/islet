using Islet.Core.Controls;
using Islet.Core.Geometry;
using Islet.Core.Island;
using SkiaSharp;

namespace Islet.App.Scene;

internal sealed partial class IslandScene
{
    private void DrawControls(SKCanvas canvas, RectF rect, ControlsState state, int hovered, byte alpha)
    {
        DrawText(canvas, Strings.Controls_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 140f);

        foreach (var tile in Enum.GetValues<QuickTile>())
        {
            var r = IslandLayout.TileRect(rect, (int)tile);
            var available = state.IsAvailable(tile);
            var active = state.IsActive(tile);
            var hover = (int)tile == hovered && available;

            _fill.Color = active
                ? (tile == QuickTile.Record ? Danger : Link).WithAlpha((byte)(alpha * (hover ? 1f : 0.92f)))
                : new SKColor(255, 255, 255, (byte)(alpha * (hover ? 0.16f : 0.09f) * (available ? 1f : 0.5f)));
            canvas.DrawRoundRect(ToSk(r), 16f, 16f, _fill);

            var ink = (active ? SKColors.White : available ? Primary : Secondary).WithAlpha((byte)(alpha * (available ? 1f : 0.5f)));
            var icon = new RectF(r.CenterX - 10f, r.Y + 13f, 20f, 20f);
            DrawTileIcon(canvas, tile, icon, ink, state);
            DrawText(canvas, available ? state.Label(tile) : Strings.Common_Unavailable, r.CenterX, r.Bottom - 13f, 11f, _bold, ink, r.Width - 8f, SKTextAlign.Center);
        }

        var status = new List<string>();
        if (state.BatteryPercent is { } battery)
            status.Add(state.Charging ? Loc.F(Strings.Common_BatteryCharging, battery) : Loc.F(Strings.Common_Battery, battery));
        status.Add(state.Network is { Length: > 0 } network ? network : Strings.Common_NotConnected);
        DrawText(canvas, string.Join("   ·   ", status), rect.CenterX, rect.Bottom - 16f, 12f, _regular, Secondary.WithAlpha(alpha), rect.Width - 40f, SKTextAlign.Center);
    }

    private void DrawTileIcon(SKCanvas canvas, QuickTile tile, RectF r, SKColor ink, ControlsState state)
    {
        _stroke.Color = ink;
        _stroke.StrokeWidth = 1.8f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        _fill.Color = ink;
        switch (tile)
        {
            case QuickTile.Wifi:
                for (var i = 0; i < 3; i++)
                {
                    var radius = 4f + i * 5f;
                    canvas.DrawArc(SKRect.Create(r.CenterX - radius, r.Bottom - 2f - radius, radius * 2f, radius * 2f), 225f, 90f, false, _stroke);
                }
                canvas.DrawCircle(r.CenterX, r.Bottom - 2f, 1.8f, _fill);
                break;
            case QuickTile.Bluetooth:
                {
                    var x = r.CenterX;
                    var top = r.Y + 1f;
                    var bottom = r.Bottom - 1f;
                    var w = r.Width * 0.24f;
                    using var path = new SKPathBuilder();
                    path.MoveTo(x - w, r.Y + r.Height * 0.3f);
                    path.LineTo(x + w, r.Y + r.Height * 0.7f);
                    path.LineTo(x, bottom);
                    path.LineTo(x, top);
                    path.LineTo(x + w, r.Y + r.Height * 0.3f);
                    path.LineTo(x - w, r.Y + r.Height * 0.7f);
                    using var shape = path.Detach();
                    canvas.DrawPath(shape, _stroke);
                    break;
                }
            case QuickTile.Speaker:
                DrawSpeaker(canvas, r, ink, state.SpeakerMuted);
                break;
            case QuickTile.Microphone:
                DrawMicrophone(canvas, r, ink, state.MicrophoneMuted);
                break;
            case QuickTile.PowerMode:
                {
                    using var bolt = Polygon(
                        new(r.X + r.Width * 0.58f, r.Y), new(r.X + r.Width * 0.22f, r.CenterY + 1f), new(r.X + r.Width * 0.48f, r.CenterY + 1f),
                        new(r.X + r.Width * 0.4f, r.Bottom), new(r.X + r.Width * 0.78f, r.CenterY - 2f), new(r.X + r.Width * 0.52f, r.CenterY - 2f));
                    canvas.DrawPath(bolt, _fill);
                    break;
                }
            case QuickTile.NightLight:
                {
                    using var moonBuilder = new SKPathBuilder();
                    using var cutBuilder = new SKPathBuilder();
                    moonBuilder.AddCircle(r.CenterX, r.CenterY, r.Width * 0.42f);
                    cutBuilder.AddCircle(r.CenterX + r.Width * 0.22f, r.CenterY - r.Width * 0.18f, r.Width * 0.36f);
                    using var moon = moonBuilder.Detach();
                    using var cut = cutBuilder.Detach();
                    using var crescent = moon.Op(cut, SKPathOp.Difference);
                    if (crescent is not null)
                        canvas.DrawPath(crescent, _fill);
                    break;
                }
            case QuickTile.Lock:
                canvas.DrawRoundRect(SKRect.Create(r.X + r.Width * 0.18f, r.CenterY - 1f, r.Width * 0.64f, r.Height * 0.5f), 3f, 3f, _fill);
                canvas.DrawArc(SKRect.Create(r.X + r.Width * 0.3f, r.Y + 1f, r.Width * 0.4f, r.Height * 0.6f), 180f, 180f, false, _stroke);
                canvas.DrawLine(r.X + r.Width * 0.3f, r.Y + r.Height * 0.3f, r.X + r.Width * 0.3f, r.CenterY, _stroke);
                canvas.DrawLine(r.X + r.Width * 0.7f, r.Y + r.Height * 0.3f, r.X + r.Width * 0.7f, r.CenterY, _stroke);
                break;
            case QuickTile.Screenshot:
                {
                    var frame = SKRect.Create(r.X + 1f, r.Y + 3f, r.Width - 2f, r.Height - 6f);
                    canvas.DrawRoundRect(frame, 3f, 3f, _stroke);
                    canvas.DrawCircle(frame.MidX, frame.MidY, 3.4f, _stroke);
                    canvas.DrawLine(frame.Left + 3f, frame.Top - 2f, frame.Left + 7f, frame.Top - 2f, _stroke);
                    break;
                }
            case QuickTile.Snip:
                {
                    using var dash = SKPathEffect.CreateDash([3f, 2.5f], 0f);
                    _stroke.PathEffect = dash;
                    canvas.DrawRoundRect(SKRect.Create(r.X + 1f, r.Y + 3f, r.Width - 2f, r.Height - 6f), 2f, 2f, _stroke);
                    _stroke.PathEffect = null;
                    canvas.DrawCircle(r.Right - 3f, r.Bottom - 3f, 2.6f, _fill);
                    break;
                }
            case QuickTile.CopyText:
                {
                    canvas.DrawLine(r.X + 3f, r.Y + 4f, r.Right - 3f, r.Y + 4f, _stroke);
                    canvas.DrawLine(r.CenterX, r.Y + 4f, r.CenterX, r.Bottom - 3f, _stroke);
                    canvas.DrawLine(r.X, r.Bottom + 1f, r.X + 4f, r.Bottom + 1f, _stroke);
                    canvas.DrawLine(r.Right - 4f, r.Bottom + 1f, r.Right, r.Bottom + 1f, _stroke);
                    break;
                }
            case QuickTile.Record:
                canvas.DrawCircle(r.CenterX, r.CenterY, r.Width / 2f - 1f, _stroke);
                if (state.Recording is null)
                    canvas.DrawCircle(r.CenterX, r.CenterY, r.Width / 4f, _fill);
                else
                    canvas.DrawRoundRect(SKRect.Create(r.CenterX - 4f, r.CenterY - 4f, 8f, 8f), 1.5f, 1.5f, _fill);
                break;
            case QuickTile.Sleep:
                DrawText(canvas, "z", r.X + r.Width * 0.3f, r.Bottom - 2f, 13f, _bold, ink, 12f, SKTextAlign.Center);
                DrawText(canvas, "z", r.X + r.Width * 0.62f, r.Y + r.Height * 0.62f, 10f, _bold, ink, 12f, SKTextAlign.Center);
                DrawText(canvas, "z", r.X + r.Width * 0.85f, r.Y + r.Height * 0.32f, 8f, _bold, ink, 12f, SKTextAlign.Center);
                break;
        }
    }

    private void DrawRecordingCompact(SKCanvas canvas, RectF rect, TimeSpan elapsed, float alpha, TimeSpan time)
    {
        var a = (byte)(255 * alpha);
        var pulse = 0.55f + 0.45f * MathF.Abs(MathF.Cos((float)time.TotalSeconds * 2.2f));
        _fill.Color = Danger.WithAlpha((byte)(a * pulse));
        canvas.DrawCircle(rect.X + rect.Height / 2f + 2f, rect.CenterY, 5.5f, _fill);
        DrawText(canvas, Strings.Controls_Recording, rect.X + rect.Height + 6f, rect.CenterY + 4.5f, 12f, _bold, Primary.WithAlpha(a), 90f);
        DrawText(canvas, Islet.Core.Widgets.FocusTimer.Format(elapsed), rect.Right - 16f, rect.CenterY + 4.5f, 13f, _bold, Danger.WithAlpha(a), 70f, SKTextAlign.Right);
    }
}
