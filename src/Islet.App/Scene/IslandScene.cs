using Islet.Core.Audio;
using Islet.Core.Geometry;
using Islet.Core.Island;
using Islet.Core.Media;
using Islet.Core.Rules;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace Islet.App.Scene;

internal sealed partial class IslandScene : IDisposable
{
    private static readonly SKColor Primary = new(245, 245, 247);
    private static readonly SKColor Secondary = new(168, 168, 176);
    private static readonly SKColor Accent = new(48, 209, 88);
    private static readonly SKColor Danger = new(255, 69, 58);
    private static readonly SKColor Warning = new(255, 159, 10);

    private readonly SKTypeface _regular;
    private readonly SKTypeface _bold;
    private readonly Dictionary<SKTypeface, SKShaper> _shapers = [];
    private readonly SKPaint _fill = new() { IsAntialias = true };
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private byte[]? _artworkSource;
    private SKImage? _artwork;
    private byte[]? _sourceIconSource;
    private SKImage? _sourceIcon;
    private SKColor _albumColor = Accent;

    // 0 = clear glass, 1 = solid. The default keeps white text readable over bright windows.
    public float GlassTint { get; set; } = 0.7f;

    // Live band levels from the speakers; null when not listening, so the bars fall back to a gentle animation.
    public float[]? AudioLevels { get; set; }

    public string? Lyric { get; set; }

    public IslandScene()
    {
        _regular = LoadTypeface(SKFontStyle.Normal);
        _bold = LoadTypeface(SKFontStyle.Bold);
    }

    public void Draw(SKCanvas canvas, IslandController island, float scale, TimeSpan time, PanelView view)
    {
        canvas.Clear(SKColors.Transparent);
        if (island.Mode == IslandMode.Hidden || island.Height < 1f)
            return;

        canvas.Save();
        canvas.Scale(scale);

        var rect = IslandLayout.IslandRect(island.Width, island.Height);
        var bounds = ToSk(rect);
        var shape = new SKRoundRect(bounds, island.CornerRadius);
        UpdateArtwork(island.Media?.Artwork);
        UpdateSourceIcon(island.Media?.SourceIcon);

        DrawGlass(canvas, shape, bounds, island);

        canvas.ClipRoundRect(shape, SKClipOperation.Intersect, true);

        var expanded = Math.Clamp((island.Expansion - 0.45f) / 0.55f, 0f, 1f);
        var collapsed = Math.Clamp(1f - island.Expansion * 2.5f, 0f, 1f);

        if (island.Mode == IslandMode.Hud && island.Hud is { } hud)
            DrawHud(canvas, rect, hud);
        else if (expanded > 0f)
        {
            var a = (byte)(255 * expanded);
            DrawTabs(canvas, rect, island.Panel == IslandPanel.Focus ? IslandPanel.Today : island.Panel, island.ChatTab, a);
            switch (island.Panel)
            {
                case IslandPanel.Clipboard:
                    DrawClipboard(canvas, rect, view, a);
                    break;
                case IslandPanel.Shelf:
                    DrawShelf(canvas, rect, view, a);
                    break;
                case IslandPanel.Controls:
                    DrawControls(canvas, rect, view.Controls, view.Hovered, a);
                    break;
                case IslandPanel.Stats:
                    DrawStats(canvas, rect, view.Stats, view, a);
                    break;
                case IslandPanel.Agents:
                    DrawAgents(canvas, rect, view.Agents, view.Hovered, time, a);
                    break;
                case IslandPanel.Today:
                    DrawToday(canvas, rect, view, a);
                    break;
                case IslandPanel.Focus:
                    DrawFocus(canvas, rect, view, time, a);
                    break;
                case IslandPanel.Notifications:
                    DrawNotifications(canvas, rect, view, a);
                    break;
                case IslandPanel.Notes:
                    DrawNotes(canvas, rect, view, time, a);
                    break;
                case IslandPanel.Call:
                    DrawCall(canvas, rect, view, a);
                    break;
                case IslandPanel.Chat:
                    DrawChat(canvas, rect, view, a);
                    break;
                default:
                    DrawExpanded(canvas, rect, island, expanded);
                    break;
            }
        }
        else if (island.Recording && collapsed > 0f && view.Controls.Recording is { } elapsed)
            DrawRecordingCompact(canvas, rect, elapsed, collapsed, time);
        else if (island.Media is { IsPlaying: true } && collapsed > 0f)
            DrawCompact(canvas, rect, collapsed, time, island.Privacy.Any, island.ChatLive ? ChatTicker(view) : null);
        else if (island.AgentActive && collapsed > 0f && view.Agents.Busiest is { } busiest)
            DrawAgentCompact(canvas, rect, busiest, collapsed, time, island.Privacy.Any);
        else if (island.TimerActive && collapsed > 0f)
            DrawTimerCompact(canvas, rect, view, collapsed);
        else if (island.ChatLive && collapsed > 0f)
            DrawChatCompact(canvas, rect, view, collapsed, island.Privacy.Any);

        if (island.Mode is IslandMode.Idle or IslandMode.Compact && island.Privacy.Any && collapsed > 0f)
            DrawPrivacyDots(canvas, rect, island.Privacy, collapsed);

        canvas.Restore();
    }

    public void Dispose()
    {
        _artwork?.Dispose();
        _cameraImage?.Dispose();
        foreach (var image in _thumbnails.Values)
            image?.Dispose();
        foreach (var shaper in _shapers.Values)
            shaper.Dispose();
        _fill.Dispose();
        _stroke.Dispose();
        _regular.Dispose();
        _bold.Dispose();
    }

    private void DrawGlass(SKCanvas canvas, SKRoundRect shape, SKRect bounds, IslandController island)
    {
        using (var tint = SKShader.CreateLinearGradient(
            new SKPoint(0, bounds.Top), new SKPoint(0, bounds.Bottom),
            [new SKColor(6, 6, 8, Lerp(70, 255, GlassTint)), new SKColor(18, 18, 22, Lerp(40, 240, GlassTint))], SKShaderTileMode.Clamp))
        {
            // A shader is multiplied by the paint's alpha, which earlier fading content may have left near zero.
            _fill.Color = SKColors.White;
            _fill.Shader = tint;
            canvas.DrawRoundRect(shape, _fill);
            _fill.Shader = null;
        }

        if (island.Media is not null && _artwork is not null && island.Expansion > 0.01f)
        {
            canvas.Save();
            canvas.ClipRoundRect(shape, SKClipOperation.Intersect, true);
            var center = new SKPoint(bounds.Left + 48f, bounds.Top + 54f);
            var glow = _albumColor.WithAlpha((byte)(90 * Math.Clamp(island.Expansion, 0f, 1f)));
            using var shader = SKShader.CreateRadialGradient(center, bounds.Width * 0.75f, [glow, glow.WithAlpha(0)], SKShaderTileMode.Clamp);
            _fill.Color = SKColors.White;
            _fill.Shader = shader;
            canvas.DrawRect(bounds, _fill);
            _fill.Shader = null;
            canvas.Restore();
        }

        // Rim light: brighter along the lower edge, where light would catch a glass lip.
        using var rim = SKShader.CreateLinearGradient(
            new SKPoint(0, bounds.Top), new SKPoint(0, bounds.Bottom),
            [new SKColor(255, 255, 255, 6), new SKColor(255, 255, 255, 46)], SKShaderTileMode.Clamp);
        _stroke.Color = SKColors.White;
        _stroke.Shader = rim;
        _stroke.StrokeWidth = 1f;
        canvas.DrawRoundRect(new SKRoundRect(SKRect.Inflate(bounds, -0.5f, -0.5f), Math.Max(0f, shape.Radii[0].X - 0.5f)), _stroke);
        _stroke.Shader = null;
    }

    private void DrawCompact(SKCanvas canvas, RectF rect, float alpha, TimeSpan time, bool makeRoomForDots, Core.Streams.ChatMessage? chat)
    {
        var art = new RectF(rect.X + 7f, rect.Y + 6f, rect.Height - 12f, rect.Height - 12f);
        DrawArtwork(canvas, art, art.Width / 2f, alpha);

        _fill.Color = Brighten(_albumColor).WithAlpha((byte)(255 * alpha));
        ReadOnlySpan<float> speeds = [5.1f, 7.3f, 6.2f, 8.4f];
        ReadOnlySpan<float> phases = [0f, 1.7f, 3.1f, 4.4f];
        const float barWidth = 3f;
        const float gap = 2.5f;
        var x = rect.Right - (makeRoomForDots ? 40f : 16f) - speeds.Length * (barWidth + gap);
        if (chat is not null)
            DrawChatLine(canvas, chat, art.Right + 10f, x - 8f, rect.CenterY + 4f, alpha);
        else if (Lyric is { Length: > 0 } lyric)
        {
            var left = art.Right + 10f;
            DrawText(canvas, lyric, (left + x - 8f) / 2f, rect.CenterY + 4f, 11.5f, _bold, Primary.WithAlpha((byte)(235 * alpha)), x - 8f - left, SKTextAlign.Center);
        }
        var maxHeight = rect.Height - 16f;
        var t = (float)time.TotalSeconds;
        for (var i = 0; i < speeds.Length; i++)
        {
            var level = AudioLevels is { } live
                ? 0.18f + 0.82f * live[i % live.Length]
                : 0.3f + 0.7f * MathF.Abs(MathF.Sin(t * speeds[i] * 0.5f + phases[i]));
            var h = maxHeight * level;
            canvas.DrawRoundRect(new SKRect(x, rect.CenterY - h / 2f, x + barWidth, rect.CenterY + h / 2f), 1.5f, 1.5f, _fill);
            x += barWidth + gap;
        }
    }

    private void DrawExpanded(SKCanvas canvas, RectF rect, IslandController island, float alpha)
    {
        var a = (byte)(255 * alpha);
        if (island.Media is not { } media)
        {
            DrawText(canvas, Strings.Media_NothingPlaying, rect.CenterX, rect.CenterY + 5f, 14f, _regular, Secondary.WithAlpha(a), rect.Width - 40f, SKTextAlign.Center);
            return;
        }

        DrawArtwork(canvas, IslandLayout.Artwork(rect), 14f, alpha);

        var title = IslandLayout.TitleArea(rect);
        var artist = IslandLayout.ArtistArea(rect);
        DrawText(canvas, media.Title, title.X, title.Bottom - 5f, 15f, _bold, Primary.WithAlpha(a), title.Width);
        DrawText(canvas, media.Artist.Length > 0 ? media.Artist : media.Source, artist.X, artist.Bottom - 4f, 13f, _regular, Secondary.WithAlpha(a), artist.Width);

        if (media.Timeline is { IsKnown: true } timeline)
            DrawProgress(canvas, rect, timeline, media.IsPlaying, a);

        _fill.Color = Primary.WithAlpha(a);
        DrawPrevious(canvas, IslandLayout.ButtonRect(rect, MediaAction.Previous));
        if (media.IsPlaying)
            DrawPause(canvas, IslandLayout.ButtonRect(rect, MediaAction.PlayPause));
        else
            DrawPlay(canvas, IslandLayout.ButtonRect(rect, MediaAction.PlayPause));
        DrawNext(canvas, IslandLayout.ButtonRect(rect, MediaAction.Next));
    }

    private void DrawProgress(SKCanvas canvas, RectF rect, MediaTimeline timeline, bool playing, byte alpha)
    {
        var now = DateTimeOffset.UtcNow;
        var bar = IslandLayout.ProgressBar(rect);
        var progress = timeline.ProgressAt(now, playing);
        var position = timeline.PositionAt(now, playing);

        var track = new SKRect(bar.X, bar.Y, bar.Right, bar.Bottom);
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.2f));
        canvas.DrawRoundRect(track, 2f, 2f, _fill);
        _fill.Color = Primary.WithAlpha(alpha);
        canvas.DrawRoundRect(new SKRect(track.Left, track.Top, track.Left + track.Width * progress, track.Bottom), 2f, 2f, _fill);

        var labelColor = Secondary.WithAlpha(alpha);
        var baseline = bar.CenterY + 4f;
        DrawText(canvas, MediaTimeline.Format(position), bar.X - 8f, baseline, 11f, _regular, labelColor, 40f, SKTextAlign.Right);
        DrawText(canvas, "-" + MediaTimeline.Format(timeline.Duration - position), bar.Right + 8f, baseline, 11f, _regular, labelColor, 44f);
    }

    private void DrawHud(SKCanvas canvas, RectF rect, HudState hud)
    {
        var icon = new RectF(rect.X + 14f, rect.Y + (rect.Height - 20f) / 2f, 20f, 20f);
        var low = hud.Kind == HudKind.Power && !hud.IsOn && hud.Level <= 0.2f;
        var color = hud.Kind switch
        {
            HudKind.Volume or HudKind.Microphone when !hud.IsOn => Danger,
            HudKind.Power when hud.IsOn => Accent,
            HudKind.Power when low => Danger,
            HudKind.CapsLock or HudKind.NumLock when !hud.IsOn => Secondary,
            HudKind.Agent => Primary,
            _ => Primary,
        };
        DrawHudIcon(canvas, icon, hud, color);

        var textX = icon.Right + 12f;
        var baseline = rect.CenterY + 5f;
        var level = Math.Clamp(hud.Level, 0f, 1f);
        var percent = $"{MathF.Round(level * 100f)}%";

        if (hud.Kind == HudKind.Power)
        {
            DrawText(canvas, hud.Label ?? "", textX, baseline, 13f, _bold, Primary, rect.Right - textX - 64f);
            DrawText(canvas, percent, rect.Right - 18f, baseline, 13f, _bold, color, 48f, SKTextAlign.Right);
            return;
        }

        if (!hud.ShowsLevel)
        {
            DrawText(canvas, hud.Label ?? "", textX, baseline, 13f, _bold, color == Secondary ? Primary : color, rect.Right - textX - 18f);
            return;
        }

        var shown = hud.IsOn ? level : 0f;
        var track = new SKRect(icon.Right + 14f, rect.CenterY - 3f, rect.Right - 58f, rect.CenterY + 3f);
        _fill.Color = new SKColor(255, 255, 255, 46);
        canvas.DrawRoundRect(track, 3f, 3f, _fill);
        if (shown > 0f)
        {
            _fill.Color = Primary;
            canvas.DrawRoundRect(new SKRect(track.Left, track.Top, track.Left + track.Width * shown, track.Bottom), 3f, 3f, _fill);
        }
        DrawText(canvas, hud.IsOn ? percent : Strings.Hud_Muted, rect.Right - 18f, baseline, 12f, _bold, color, 48f, SKTextAlign.Right);
    }

    private void DrawHudIcon(SKCanvas canvas, RectF icon, HudState hud, SKColor color)
    {
        switch (hud.Kind)
        {
            case HudKind.Volume:
                DrawSpeaker(canvas, icon, color, !hud.IsOn);
                break;
            case HudKind.Microphone:
                DrawMicrophone(canvas, icon, color, !hud.IsOn);
                break;
            case HudKind.Brightness:
                DrawSun(canvas, icon, color);
                break;
            case HudKind.Power:
                DrawBattery(canvas, icon, color, hud.Level, hud.IsOn);
                break;
            case HudKind.CapsLock or HudKind.NumLock:
                DrawKeycap(canvas, icon, color, hud.Kind == HudKind.CapsLock ? "A" : "1");
                break;
            case HudKind.AudioDevice:
                DrawHeadphones(canvas, icon, color);
                break;
            case HudKind.Copied:
                DrawCheck(canvas, icon, Accent);
                break;
            case HudKind.Notification:
                DrawBell(canvas, icon, Primary);
                break;
            case HudKind.Timer:
                DrawCheck(canvas, icon, Accent);
                break;
            case HudKind.Agent:
                DrawAgentGlyph(canvas, icon, hud.IsOn ? Warning : Accent);
                break;
        }
    }

    private void DrawBell(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.7f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        _stroke.StrokeJoin = SKStrokeJoin.Round;
        using var builder = new SKPathBuilder();
        builder.MoveTo(r.X + 2f, r.Y + r.Height * 0.74f);
        builder.LineTo(r.Right - 2f, r.Y + r.Height * 0.74f);
        builder.LineTo(r.Right - 4.5f, r.Y + r.Height * 0.62f);
        builder.LineTo(r.Right - 4.5f, r.Y + r.Height * 0.42f);
        builder.ArcTo(SKRect.Create(r.X + 4.5f, r.Y + 2f, r.Width - 9f, r.Height * 0.7f), 0f, -180f, false);
        builder.LineTo(r.X + 4.5f, r.Y + r.Height * 0.62f);
        builder.Close();
        using var bell = builder.Detach();
        canvas.DrawPath(bell, _stroke);
        canvas.DrawLine(r.CenterX - 2f, r.Bottom - 1.5f, r.CenterX + 2f, r.Bottom - 1.5f, _stroke);
    }

    private void DrawCheck(SKCanvas canvas, RectF r, SKColor color)
    {
        _fill.Color = color;
        canvas.DrawCircle(r.CenterX, r.CenterY, r.Width / 2f, _fill);
        _stroke.Color = SKColors.Black;
        _stroke.StrokeWidth = 2f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        canvas.DrawLine(r.X + r.Width * 0.28f, r.CenterY, r.X + r.Width * 0.45f, r.Y + r.Height * 0.68f, _stroke);
        canvas.DrawLine(r.X + r.Width * 0.45f, r.Y + r.Height * 0.68f, r.X + r.Width * 0.74f, r.Y + r.Height * 0.34f, _stroke);
    }

    private void DrawSun(SKCanvas canvas, RectF r, SKColor color)
    {
        _fill.Color = color;
        canvas.DrawCircle(r.CenterX, r.CenterY, r.Width * 0.22f, _fill);
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.8f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 4f);
            canvas.DrawLine(r.CenterX + cos * r.Width * 0.34f, r.CenterY + sin * r.Width * 0.34f,
                r.CenterX + cos * r.Width * 0.48f, r.CenterY + sin * r.Width * 0.48f, _stroke);
        }
    }

    private void DrawBattery(SKCanvas canvas, RectF r, SKColor color, float level, bool charging)
    {
        var body = SKRect.Create(r.X, r.Y + r.Height * 0.25f, r.Width * 0.86f, r.Height * 0.5f);
        _stroke.Color = color.WithAlpha(200);
        _stroke.StrokeWidth = 1.5f;
        canvas.DrawRoundRect(body, 2.5f, 2.5f, _stroke);
        _fill.Color = color;
        canvas.DrawRoundRect(SKRect.Create(body.Right + 1f, r.CenterY - r.Height * 0.1f, r.Width * 0.1f, r.Height * 0.2f), 1f, 1f, _fill);
        var inner = SKRect.Inflate(body, -2.5f, -2.5f);
        canvas.DrawRoundRect(SKRect.Create(inner.Left, inner.Top, inner.Width * Math.Clamp(level, 0.05f, 1f), inner.Height), 1f, 1f, _fill);
        if (charging)
        {
            _fill.Color = SKColors.Black.WithAlpha(180);
            using var bolt = Polygon(
                new(body.MidX + 1f, body.Top + 1.5f), new(body.MidX - 3f, body.MidY + 0.5f), new(body.MidX, body.MidY + 0.5f),
                new(body.MidX - 1f, body.Bottom - 1.5f), new(body.MidX + 3f, body.MidY - 0.5f), new(body.MidX, body.MidY - 0.5f));
            canvas.DrawPath(bolt, _fill);
        }
    }

    private void DrawKeycap(SKCanvas canvas, RectF r, SKColor color, string glyph)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.5f;
        canvas.DrawRoundRect(SKRect.Inflate(ToSk(r), -1f, -1f), 4f, 4f, _stroke);
        DrawText(canvas, glyph, r.CenterX, r.CenterY + 4.5f, 12f, _bold, color, r.Width, SKTextAlign.Center);
    }

    private void DrawHeadphones(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.8f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        canvas.DrawArc(SKRect.Create(r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height * 1.1f), 180f, 180f, false, _stroke);
        _fill.Color = color;
        canvas.DrawRoundRect(SKRect.Create(r.X, r.CenterY, r.Width * 0.26f, r.Height * 0.45f), 2f, 2f, _fill);
        canvas.DrawRoundRect(SKRect.Create(r.Right - r.Width * 0.26f, r.CenterY, r.Width * 0.26f, r.Height * 0.45f), 2f, 2f, _fill);
    }

    // Orange = microphone, green = camera, matching the convention people know from phones.
    private void DrawPrivacyDots(SKCanvas canvas, RectF rect, PrivacyState privacy, float alpha)
    {
        var x = rect.Right - 14f;
        if (privacy.CameraInUse)
        {
            _fill.Color = Accent.WithAlpha((byte)(255 * alpha));
            canvas.DrawCircle(x, rect.CenterY, 3.5f, _fill);
            x -= 11f;
        }
        if (privacy.MicrophoneInUse)
        {
            _fill.Color = Warning.WithAlpha((byte)(255 * alpha));
            canvas.DrawCircle(x, rect.CenterY, 3.5f, _fill);
        }
    }

    private void DrawArtwork(SKCanvas canvas, RectF rect, float radius, float alpha)
    {
        var dest = ToSk(rect);
        canvas.Save();
        canvas.ClipRoundRect(new SKRoundRect(dest, radius), SKClipOperation.Intersect, true);
        if (_artwork is { } image)
        {
            var side = Math.Min(image.Width, image.Height);
            var source = SKRect.Create((image.Width - side) / 2f, (image.Height - side) / 2f, side, side);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * alpha)) };
            canvas.DrawImage(image, source, dest, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        }
        else if (_sourceIcon is { } icon)
        {
            // No artwork (Netflix, YouTube in a browser): the playing app's icon on a soft tile.
            _fill.Color = new SKColor(58, 58, 64, (byte)(255 * alpha));
            canvas.DrawRect(dest, _fill);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * alpha)) };
            var inset = SKRect.Inflate(dest, -dest.Width * 0.2f, -dest.Height * 0.2f);
            canvas.DrawImage(icon, inset, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        }
        else
        {
            _fill.Color = new SKColor(58, 58, 64, (byte)(255 * alpha));
            canvas.DrawRect(dest, _fill);
            _fill.Color = Secondary.WithAlpha((byte)(200 * alpha));
            DrawNote(canvas, rect);
        }
        canvas.Restore();
    }

    private void DrawNote(SKCanvas canvas, RectF r)
    {
        var s = r.Width / 24f;
        var x = r.X + r.Width * 0.3f;
        var y = r.Y + r.Height * 0.25f;
        canvas.DrawRect(SKRect.Create(x + 6f * s, y, 1.6f * s, 9f * s), _fill);
        canvas.DrawRect(SKRect.Create(x + 6f * s, y, 6f * s, 2f * s), _fill);
        canvas.DrawOval(new SKPoint(x + 4.2f * s, y + 9.5f * s), new SKSize(2.6f * s, 2f * s), _fill);
    }

    private void DrawText(SKCanvas canvas, string text, float x, float baseline, float size, SKTypeface typeface, SKColor color, float maxWidth, SKTextAlign align = SKTextAlign.Left)
    {
        if (text.Length == 0)
            return;

        var face = CoverageTypeface(text, typeface);
        using var font = new SKFont(face, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
        text = Ellipsize(text, font, maxWidth);
        _fill.Color = color;
        canvas.DrawShapedText(Shaper(face), text, x, baseline, align, font, _fill);
    }

    private static string Ellipsize(string text, SKFont font, float maxWidth)
    {
        if (font.MeasureText(text) <= maxWidth)
            return text;
        var length = text.Length;
        while (length > 0 && font.MeasureText(string.Concat(text.AsSpan(0, length), "…")) > maxWidth)
            length--;
        if (length > 0 && char.IsHighSurrogate(text[length - 1]))
            length--;
        return string.Concat(text.AsSpan(0, length).TrimEnd(), "…");
    }

    private SKShaper Shaper(SKTypeface face)
    {
        if (!_shapers.TryGetValue(face, out var shaper))
            _shapers[face] = shaper = new SKShaper(face);
        return shaper;
    }

    // Song titles are often in scripts Segoe UI lacks (Devanagari, CJK); pick a system font that covers them.
    private static SKTypeface CoverageTypeface(string text, SKTypeface preferred)
    {
        using var probe = new SKFont(preferred);
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value < 0x80 || probe.ContainsGlyph(rune.Value))
                continue;
            return SKFontManager.Default.MatchCharacter(preferred.FamilyName, preferred.FontStyle, null, rune.Value) ?? preferred;
        }
        return preferred;
    }

    private static SKTypeface LoadTypeface(SKFontStyle style)
    {
        foreach (var family in (ReadOnlySpan<string>)["Segoe UI Variable Text", "Segoe UI"])
        {
            var face = SKTypeface.FromFamilyName(family, style);
            if (face.FamilyName == family)
                return face;
            face.Dispose();
        }
        return SKTypeface.FromFamilyName(null, style);
    }

    private void UpdateSourceIcon(byte[]? source)
    {
        if (ReferenceEquals(source, _sourceIconSource))
            return;
        _sourceIconSource = source;
        _sourceIcon?.Dispose();
        _sourceIcon = source is null ? null : SKImage.FromEncodedData(source);
    }

    private void UpdateArtwork(byte[]? source)
    {
        if (ReferenceEquals(source, _artworkSource))
            return;
        _artworkSource = source;
        _artwork?.Dispose();
        _artwork = source is null ? null : SKImage.FromEncodedData(source);
        _albumColor = _artwork is null ? Accent : AverageColor(_artwork);
    }

    private static SKColor AverageColor(SKImage image)
    {
        using var small = new SKBitmap(8, 8, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(small))
            canvas.DrawImage(image, SKRect.Create(0, 0, 8, 8), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        float r = 0, g = 0, b = 0;
        foreach (var c in small.Pixels)
        {
            r += c.Red;
            g += c.Green;
            b += c.Blue;
        }
        var n = small.Pixels.Length;
        return new SKColor((byte)(r / n), (byte)(g / n), (byte)(b / n));
    }

    // Dark album covers would give near-black bars; lift lightness while keeping hue.
    private static SKColor Brighten(SKColor color)
    {
        color.ToHsl(out var h, out var s, out var l);
        return SKColor.FromHsl(h, Math.Max(s, 55f), Math.Clamp(l, 58f, 72f));
    }

    private void DrawPlay(SKCanvas canvas, RectF r)
    {
        using var path = Polygon(
            new(r.X + r.Width * 0.3f, r.Y + r.Height * 0.2f),
            new(r.X + r.Width * 0.82f, r.CenterY),
            new(r.X + r.Width * 0.3f, r.Y + r.Height * 0.8f));
        canvas.DrawPath(path, _fill);
    }

    private void DrawPause(SKCanvas canvas, RectF r)
    {
        var w = r.Width * 0.18f;
        var top = r.Y + r.Height * 0.2f;
        var bottom = r.Y + r.Height * 0.8f;
        canvas.DrawRoundRect(new SKRect(r.CenterX - w * 1.5f, top, r.CenterX - w * 0.5f, bottom), 2f, 2f, _fill);
        canvas.DrawRoundRect(new SKRect(r.CenterX + w * 0.5f, top, r.CenterX + w * 1.5f, bottom), 2f, 2f, _fill);
    }

    private void DrawNext(SKCanvas canvas, RectF r) => DrawSkip(canvas, r, 1f);

    private void DrawPrevious(SKCanvas canvas, RectF r) => DrawSkip(canvas, r, -1f);

    private void DrawSkip(SKCanvas canvas, RectF r, float direction)
    {
        canvas.Save();
        canvas.Translate(r.CenterX, r.CenterY);
        canvas.Scale(direction, 1f);
        var s = r.Width * 0.28f;
        using var path = Polygon(new(-s, -s), new(s * 0.5f, 0f), new(-s, s));
        canvas.DrawPath(path, _fill);
        canvas.DrawRoundRect(new SKRect(s * 0.6f, -s, s * 0.95f, s), 1f, 1f, _fill);
        canvas.Restore();
    }

    private void DrawSpeaker(SKCanvas canvas, RectF r, SKColor color, bool muted)
    {
        _fill.Color = color;
        using var body = Polygon(
            new(r.X, r.Y + r.Height * 0.35f),
            new(r.X + r.Width * 0.25f, r.Y + r.Height * 0.35f),
            new(r.X + r.Width * 0.55f, r.Y + r.Height * 0.1f),
            new(r.X + r.Width * 0.55f, r.Y + r.Height * 0.9f),
            new(r.X + r.Width * 0.25f, r.Y + r.Height * 0.65f),
            new(r.X, r.Y + r.Height * 0.65f));
        canvas.DrawPath(body, _fill);

        _stroke.Color = color;
        _stroke.StrokeWidth = 1.8f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        if (muted)
        {
            canvas.DrawLine(r.X + r.Width * 0.7f, r.Y + r.Height * 0.35f, r.Right, r.Y + r.Height * 0.65f, _stroke);
            canvas.DrawLine(r.X + r.Width * 0.7f, r.Y + r.Height * 0.65f, r.Right, r.Y + r.Height * 0.35f, _stroke);
            return;
        }
        var arc = SKRect.Create(r.X + r.Width * 0.35f, r.Y + r.Height * 0.2f, r.Width * 0.55f, r.Height * 0.6f);
        canvas.DrawArc(arc, -50f, 100f, false, _stroke);
    }

    private void DrawMicrophone(SKCanvas canvas, RectF r, SKColor color, bool muted)
    {
        _fill.Color = color;
        canvas.DrawRoundRect(SKRect.Create(r.CenterX - r.Width * 0.18f, r.Y, r.Width * 0.36f, r.Height * 0.62f), r.Width * 0.18f, r.Width * 0.18f, _fill);

        _stroke.Color = color;
        _stroke.StrokeWidth = 1.8f;
        _stroke.StrokeCap = SKStrokeCap.Round;
        canvas.DrawArc(SKRect.Create(r.CenterX - r.Width * 0.32f, r.Y + r.Height * 0.15f, r.Width * 0.64f, r.Height * 0.6f), 0f, 180f, false, _stroke);
        canvas.DrawLine(r.CenterX, r.Y + r.Height * 0.75f, r.CenterX, r.Bottom, _stroke);
        if (muted)
            canvas.DrawLine(r.X + r.Width * 0.1f, r.Y + r.Height * 0.05f, r.Right - r.Width * 0.1f, r.Bottom - r.Height * 0.05f, _stroke);
    }

    private static SKPath Polygon(params ReadOnlySpan<SKPoint> points)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(points[0]);
        foreach (var point in points[1..])
            builder.LineTo(point);
        builder.Close();
        return builder.Detach();
    }

    private static byte Lerp(float from, float to, float t) => (byte)(from + (to - from) * Math.Clamp(t, 0f, 1f));

    private static SKRect ToSk(RectF r) => SKRect.Create(r.X, r.Y, r.Width, r.Height);
}
