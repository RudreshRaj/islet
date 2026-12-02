using Islet.App.Services;
using Islet.Core.Geometry;
using Islet.Core.Island;
using SkiaSharp;

namespace Islet.App.Scene;

internal sealed partial class IslandScene
{
    private SKImage? _cameraImage;
    private long _cameraVersion;

    private void DrawCall(SKCanvas canvas, RectF rect, PanelView view, byte alpha)
    {
        var call = view.Call;
        var micMuted = view.Controls.MicrophoneMuted;
        DrawText(canvas, Strings.Call_Title, rect.X + 20f, rect.Y + 31f, 15f, _bold, Primary.WithAlpha(alpha), 140f);

        var preview = IslandLayout.CallPreview(rect);
        var previewRect = ToSk(preview);
        canvas.Save();
        canvas.ClipRoundRect(new SKRoundRect(previewRect, 16f), SKClipOperation.Intersect, true);
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.06f));
        canvas.DrawRect(previewRect, _fill);
        if (CameraImage(call.Frame) is { } image)
        {
            // Mirrored like a real mirror, and cropped to fill the box.
            var scale = Math.Max(preview.Width / image.Width, preview.Height / image.Height);
            var w = image.Width * scale;
            var h = image.Height * scale;
            canvas.Translate(preview.CenterX, preview.CenterY);
            canvas.Scale(-1f, 1f);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(alpha) };
            canvas.DrawImage(image, SKRect.Create(-w / 2f, -h / 2f, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
        }
        else
        {
            var (headline, hint) = call.CameraProblem is { } problem ? (problem, "")
                : call.CameraOn ? (Strings.Call_StartingCamera, "")
                : (Strings.Call_CameraPreview, Strings.Call_CameraPreviewHint);
            DrawCameraGlyph(canvas, new RectF(preview.CenterX - 12f, preview.CenterY - 30f, 24f, 24f), Secondary.WithAlpha(alpha));
            DrawText(canvas, headline, preview.CenterX, preview.CenterY + 14f, 12.5f, _bold, Primary.WithAlpha(alpha), preview.Width - 20f, SKTextAlign.Center);
            if (hint.Length > 0)
                DrawText(canvas, hint, preview.CenterX, preview.CenterY + 32f, 11f, _regular, Secondary.WithAlpha(alpha), preview.Width - 20f, SKTextAlign.Center);
        }
        canvas.Restore();

        var details = IslandLayout.CallDetails(rect);
        DrawText(canvas, Strings.Call_Microphone, details.X, details.Y + 12f, 11f, _regular, Secondary.WithAlpha(alpha), details.Width);
        DrawText(canvas, call.Microphone, details.X, details.Y + 29f, 12.5f, _bold, Primary.WithAlpha(alpha), details.Width);

        var meter = new SKRect(details.X, details.Y + 38f, details.Right, details.Y + 44f);
        _fill.Color = new SKColor(255, 255, 255, (byte)(alpha * 0.1f));
        canvas.DrawRoundRect(meter, 3f, 3f, _fill);
        var level = micMuted ? 0f : Math.Clamp(MathF.Sqrt(call.MicrophoneLevel), 0f, 1f);
        if (level > 0.01f)
        {
            _fill.Color = (level > 0.92f ? Warning : Accent).WithAlpha(alpha);
            canvas.DrawRoundRect(new SKRect(meter.Left, meter.Top, meter.Left + meter.Width * level, meter.Bottom), 3f, 3f, _fill);
        }

        DrawText(canvas, Strings.Call_Speakers, details.X, details.Y + 70f, 11f, _regular, Secondary.WithAlpha(alpha), details.Width);
        DrawText(canvas, call.Speakers, details.X, details.Y + 87f, 12.5f, _bold, Primary.WithAlpha(alpha), details.Width);

        DrawCallButton(canvas, IslandLayout.CallButton(rect, 0), micMuted ? Strings.Call_Unmute : Strings.Call_Mute, micMuted, danger: micMuted, view.Hovered == 0, alpha);
        DrawCallButton(canvas, IslandLayout.CallButton(rect, 1), call.CameraOn ? Strings.Call_StopCamera : Strings.Call_Camera, call.CameraOn, danger: false, view.Hovered == 1, alpha);
    }

    private void DrawCallButton(SKCanvas canvas, RectF r, string label, bool active, bool danger, bool hovered, byte alpha)
    {
        _fill.Color = active
            ? (danger ? Danger : Link).WithAlpha(alpha)
            : new SKColor(255, 255, 255, (byte)(alpha * (hovered ? 0.16f : 0.09f)));
        canvas.DrawRoundRect(ToSk(r), r.Height / 2f, r.Height / 2f, _fill);
        DrawText(canvas, label, r.CenterX, r.CenterY + 4f, 11.5f, _bold, (active ? SKColors.White : Primary).WithAlpha(alpha), r.Width - 8f, SKTextAlign.Center);
    }

    private SKImage? CameraImage(CameraFrame? frame)
    {
        if (frame is null)
        {
            _cameraImage?.Dispose();
            _cameraImage = null;
            return null;
        }
        if (frame.Version != _cameraVersion || _cameraImage is null)
        {
            _cameraImage?.Dispose();
            _cameraImage = SKImage.FromPixelCopy(new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Premul), frame.Pixels);
            _cameraVersion = frame.Version;
        }
        return _cameraImage;
    }

    private void DrawCameraGlyph(SKCanvas canvas, RectF r, SKColor color)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = 1.5f;
        _stroke.StrokeJoin = SKStrokeJoin.Round;
        var body = SKRect.Create(r.X, r.Y + r.Height * 0.22f, r.Width * 0.68f, r.Height * 0.56f);
        canvas.DrawRoundRect(body, 2.5f, 2.5f, _stroke);
        using var lens = new SKPathBuilder();
        lens.MoveTo(body.Right + 1f, r.CenterY - 1.5f);
        lens.LineTo(r.Right, r.Y + r.Height * 0.25f);
        lens.LineTo(r.Right, r.Bottom - r.Height * 0.25f);
        lens.LineTo(body.Right + 1f, r.CenterY + 1.5f);
        lens.Close();
        using var path = lens.Detach();
        canvas.DrawPath(path, _stroke);
    }
}
