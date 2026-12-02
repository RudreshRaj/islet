using Islet.Core.Geometry;
using Islet.Core.Island;
using Islet.Core.Stats;
using SkiaSharp;

namespace Islet.App.Scene;

internal sealed partial class IslandScene
{
    private static readonly SKColor CpuColor = new(0x5C, 0xC8, 0xFF);
    private static readonly SKColor GpuColor = new(0xB3, 0x8C, 0xFF);
    private static readonly SKColor MemoryColor = new(0x5E, 0xE0, 0xA8);
    private static readonly SKColor NetworkColor = new(0xFF, 0xB8, 0x5C);

    private void DrawStats(SKCanvas canvas, RectF rect, SystemStats stats, PanelView view, byte alpha)
    {
        DrawText(canvas, Strings.Stats_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 140f);

        DrawStatCard(canvas, IslandLayout.StatCard(rect, 0), "CPU", SystemStats.FormatPercent(stats.Cpu.Latest), null,
            stats.Cpu, 1f, CpuColor, alpha);
        var fps = view.Fps is { } reading ? Loc.F(Strings.Stats_Fps, reading.Fps, reading.App)
            : view.FpsStatus == Services.FpsStatus.NeedsPermission ? Strings.Stats_FpsNeedsPermission
            : null;
        DrawStatCard(canvas, IslandLayout.StatCard(rect, 1), "GPU", stats.HasGpu ? SystemStats.FormatPercent(stats.Gpu.Latest) : "–", fps,
            stats.Gpu, 1f, GpuColor, alpha);
        DrawStatCard(canvas, IslandLayout.StatCard(rect, 2), Strings.Stats_Memory, SystemStats.FormatPercent(stats.Memory.Latest),
            Loc.F(Strings.Stats_MemoryOf, SystemStats.FormatBytes(stats.MemoryUsed), SystemStats.FormatBytes(stats.MemoryTotal)),
            stats.Memory, 1f, MemoryColor, alpha);

        // Network scale follows the busiest moment in view, with a floor so idle chatter stays flat.
        var scale = Math.Max(64f * 1024f, Math.Max(stats.Download.Max, stats.Upload.Max));
        DrawStatCard(canvas, IslandLayout.StatCard(rect, 3), Strings.Stats_Network, "↓ " + SystemStats.FormatRate(stats.Download.Latest),
            "↑ " + SystemStats.FormatRate(stats.Upload.Latest), stats.Download, scale, NetworkColor, alpha);
    }

    private void DrawStatCard(SKCanvas canvas, RectF card, string label, string value, string? detail, History history, float max, SKColor color, byte alpha)
    {
        _fill.Shader = null;
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.07f));
        canvas.DrawRoundRect(ToSk(card), 14f, 14f, _fill);

        canvas.Save();
        canvas.ClipRoundRect(new SKRoundRect(ToSk(card), 14f), SKClipOperation.Intersect, true);
        DrawSparkline(canvas, card, history, max, color, alpha);
        canvas.Restore();

        DrawText(canvas, label, card.X + 12f, card.Y + 20f, 11f, _regular, Secondary.WithAlpha(alpha), card.Width - 24f);
        DrawText(canvas, value, card.X + 12f, card.Y + 42f, 18f, _bold, Primary.WithAlpha(alpha), card.Width - 24f);
        if (detail is not null)
            DrawText(canvas, detail, card.Right - 12f, card.Y + 20f, 11f, _regular, Secondary.WithAlpha(alpha), card.Width - 70f, SKTextAlign.Right);
    }

    private void DrawSparkline(SKCanvas canvas, RectF card, History history, float max, SKColor color, byte alpha)
    {
        if (history.Count < 2 || max <= 0f)
            return;
        var bottom = card.Bottom;
        var height = card.Height * 0.5f;
        var step = card.Width / (history.Capacity - 1);
        var x0 = card.Right - (history.Count - 1) * step;

        using var builder = new SKPathBuilder();
        for (var i = 0; i < history.Count; i++)
        {
            var x = x0 + i * step;
            var y = bottom - 4f - Math.Clamp(history[i] / max, 0f, 1f) * height;
            if (i == 0)
                builder.MoveTo(x, y);
            else
                builder.LineTo(x, y);
        }
        using var line = builder.Detach();

        using var areaBuilder = new SKPathBuilder();
        areaBuilder.AddPath(line);
        areaBuilder.LineTo(card.Right, bottom);
        areaBuilder.LineTo(x0, bottom);
        areaBuilder.Close();
        using var area = areaBuilder.Detach();

        using var gradient = SKShader.CreateLinearGradient(
            new SKPoint(0, bottom - height - 4f), new SKPoint(0, bottom),
            [color.WithAlpha((byte)(alpha * 0.35f)), color.WithAlpha(0)], SKShaderTileMode.Clamp);
        _fill.Color = SKColors.White;
        _fill.Shader = gradient;
        canvas.DrawPath(area, _fill);
        _fill.Shader = null;

        _stroke.Color = color.WithAlpha(alpha);
        _stroke.StrokeWidth = 1.6f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        _stroke.StrokeJoin = SKStrokeJoin.Round;
        canvas.DrawPath(line, _stroke);
    }
}
