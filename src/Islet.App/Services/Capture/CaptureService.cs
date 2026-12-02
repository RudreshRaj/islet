using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Islet.App.Services;

internal static class CaptureService
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

    // Physical pixels of one monitor (the process is per-monitor DPI aware). Returns the saved PNG.
    public static (string Path, byte[] Png, int Width, int Height) Screenshot(System.Drawing.Rectangle bounds)
    {
        using var bitmap = new System.Drawing.Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        var png = stream.ToArray();

        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, $"Screenshot {DateTime.Now:yyyy-MM-dd HHmmss}.png");
        File.WriteAllBytes(path, png);
        return (path, png, bounds.Width, bounds.Height);
    }

    // The Windows snipping overlay; whatever the user selects lands on the clipboard.
    public static void Snip() => Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });

    // On-device text recognition in the user's language (Windows.Media.Ocr); null when nothing readable was found.
    public static async Task<string?> RecognizeAsync(byte[] png)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null)
            return null;
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(png.AsBuffer());
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        var text = string.Join(Environment.NewLine, result.Lines.Select(l => l.Text)).Trim();
        return text.Length == 0 ? null : text;
    }
}
