using System.Runtime.InteropServices;
using Islet.Core.Clipboard;
using SkiaSharp;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;
using Windows.Win32.System.Ole;
using Windows.Win32.UI.Shell;

namespace Islet.App.Services;

// Reads and writes the Windows clipboard on the UI thread. Content that password managers mark as private is skipped.
internal sealed unsafe class ClipboardService : IDisposable
{
    private const uint CfUnicodeText = 13;
    private const uint CfHDrop = 15;
    private const uint CfDib = 8;
    private const int MaxTextLength = 100_000;

    private readonly HWND _hwnd;
    private readonly uint _png;
    private readonly uint _exclude;
    private readonly uint _canInclude;
    private readonly uint _viewerIgnore;
    private uint _ownSequence;

    public ClipboardService(HWND hwnd)
    {
        _hwnd = hwnd;
        _png = Register("PNG");
        _exclude = Register("ExcludeClipboardContentFromMonitorProcessing");
        _canInclude = Register("CanIncludeInClipboardHistory");
        _viewerIgnore = Register("Clipboard Viewer Ignore");
        PInvoke.AddClipboardFormatListener(hwnd);
    }

    // True when the latest clipboard change was our own write (no "Copied" HUD for that).
    public bool LastChangeWasOurs => PInvoke.GetClipboardSequenceNumber() == _ownSequence;

    public ClipItem? Read(DateTimeOffset now)
    {
        if (!Open())
            return null;
        try
        {
            if (IsPrivate())
                return null;
            if (PInvoke.IsClipboardFormatAvailable(CfHDrop) && ReadFiles() is { Count: > 0 } files)
                return ClipItem.FromFiles(files, now);
            if (PInvoke.IsClipboardFormatAvailable(CfUnicodeText) && ReadText() is { Length: > 0 } text)
                return ClipItem.FromText(text, now);
            if (ReadImage(now) is { } image)
                return image;
            return null;
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    public bool Write(ClipItem item)
    {
        if (!Open())
            return false;
        try
        {
            PInvoke.EmptyClipboard();
            switch (item.Kind)
            {
                case ClipKind.Files when item.Files is { } files:
                    SetFiles(files);
                    break;
                case ClipKind.Image when item.Image is { } png:
                    SetImage(png);
                    break;
                default:
                    SetBytes(CfUnicodeText, MemoryMarshal.AsBytes((item.Text + "\0").AsSpan()));
                    break;
            }
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
        _ownSequence = PInvoke.GetClipboardSequenceNumber();
        return true;
    }

    public void Dispose() => PInvoke.RemoveClipboardFormatListener(_hwnd);

    private static uint Register(string name)
    {
        fixed (char* p = name)
            return PInvoke.RegisterClipboardFormat(p);
    }

    // Another app can hold the clipboard for a moment right after it changes.
    private bool Open()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            if (PInvoke.OpenClipboard(_hwnd))
                return true;
            Thread.Sleep(15);
        }
        return false;
    }

    private bool IsPrivate()
    {
        if (PInvoke.IsClipboardFormatAvailable(_exclude) || PInvoke.IsClipboardFormatAvailable(_viewerIgnore))
            return true;
        if (!PInvoke.IsClipboardFormatAvailable(_canInclude))
            return false;
        var bytes = GetBytes(_canInclude);
        return bytes is { Length: >= 4 } && BitConverter.ToInt32(bytes) == 0;
    }

    private static string? ReadText()
    {
        var handle = PInvoke.GetClipboardData(CfUnicodeText);
        if (handle.IsNull)
            return null;
        var global = (HGLOBAL)handle.Value;
        var p = (char*)PInvoke.GlobalLock(global);
        if (p is null)
            return null;
        try
        {
            var max = (int)Math.Min((nuint)MaxTextLength, PInvoke.GlobalSize(global) / sizeof(char));
            var length = new ReadOnlySpan<char>(p, max).IndexOf('\0');
            return new string(p, 0, length < 0 ? max : length);
        }
        finally
        {
            PInvoke.GlobalUnlock(global);
        }
    }

    private static List<string>? ReadFiles()
    {
        var handle = PInvoke.GetClipboardData(CfHDrop);
        if (handle.IsNull)
            return null;
        var drop = (HDROP)handle.Value;
        return QueryFiles(drop);
    }

    public static List<string> QueryFiles(HDROP drop)
    {
        var count = PInvoke.DragQueryFile(drop, 0xFFFFFFFF, null, 0);
        var files = new List<string>((int)count);
        Span<char> buffer = stackalloc char[1024];
        fixed (char* p = buffer)
        {
            for (uint i = 0; i < count; i++)
            {
                var length = PInvoke.DragQueryFile(drop, i, p, (uint)buffer.Length);
                if (length > 0)
                    files.Add(new string(p, 0, (int)length));
            }
        }
        return files;
    }

    private ClipItem? ReadImage(DateTimeOffset now)
    {
        byte[]? encoded = null;
        if (PInvoke.IsClipboardFormatAvailable(_png))
            encoded = GetBytes(_png);
        else if (PInvoke.IsClipboardFormatAvailable(CfDib) && GetBytes(CfDib) is { } dib)
            encoded = DibToBmp(dib);
        if (encoded is null)
            return null;

        using var image = SKImage.FromEncodedData(encoded);
        if (image is null)
            return null;
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return ClipItem.FromImage(png.ToArray(), image.Width, image.Height, now);
    }

    // A CF_DIB is a BMP file without its 14-byte file header.
    private static byte[] DibToBmp(byte[] dib)
    {
        var headerSize = BitConverter.ToInt32(dib, 0);
        var bitCount = BitConverter.ToUInt16(dib, 14);
        var compression = BitConverter.ToUInt32(dib, 16);
        var colorsUsed = BitConverter.ToUInt32(dib, 32);
        var colors = colorsUsed != 0 ? colorsUsed : bitCount <= 8 ? 1u << bitCount : 0u;
        var masks = headerSize == 40 && compression == 3 ? 12 : 0;
        var offset = 14 + headerSize + masks + (int)colors * 4;

        var bmp = new byte[14 + dib.Length];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BitConverter.TryWriteBytes(bmp.AsSpan(2), bmp.Length);
        BitConverter.TryWriteBytes(bmp.AsSpan(10), offset);
        dib.CopyTo(bmp, 14);
        return bmp;
    }

    private static byte[]? GetBytes(uint format)
    {
        var handle = PInvoke.GetClipboardData(format);
        if (handle.IsNull)
            return null;
        var global = (HGLOBAL)handle.Value;
        var p = PInvoke.GlobalLock(global);
        if (p is null)
            return null;
        try
        {
            return new ReadOnlySpan<byte>(p, (int)PInvoke.GlobalSize(global)).ToArray();
        }
        finally
        {
            PInvoke.GlobalUnlock(global);
        }
    }

    // On success the clipboard owns the memory, so it is only freed when SetClipboardData fails.
    private static void SetBytes(uint format, ReadOnlySpan<byte> bytes)
    {
        var global = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, (nuint)bytes.Length);
        if (global.IsNull)
            return;
        var p = PInvoke.GlobalLock(global);
        bytes.CopyTo(new Span<byte>(p, bytes.Length));
        PInvoke.GlobalUnlock(global);
        if (PInvoke.SetClipboardData(format, (HANDLE)global.Value).IsNull)
            PInvoke.GlobalFree(global);
    }

    private static void SetFiles(IReadOnlyList<string> files)
    {
        var paths = string.Join('\0', files) + "\0\0";
        var header = new DROPFILES { pFiles = (uint)sizeof(DROPFILES), fWide = true };
        var bytes = new byte[sizeof(DROPFILES) + paths.Length * sizeof(char)];
        MemoryMarshal.Write(bytes, in header);
        MemoryMarshal.AsBytes(paths.AsSpan()).CopyTo(bytes.AsSpan(sizeof(DROPFILES)));
        SetBytes(CfHDrop, bytes);
    }

    private void SetImage(byte[] png)
    {
        SetBytes(_png, png);
        using var bitmap = SKBitmap.Decode(png);
        if (bitmap is null)
            return;

        // Bottom-up 32-bit DIB for apps that don't read PNG from the clipboard.
        using var bgra = bitmap.Copy(SKColorType.Bgra8888);
        var stride = bgra.Width * 4;
        var dib = new byte[40 + stride * bgra.Height];
        BitConverter.TryWriteBytes(dib.AsSpan(0), 40);
        BitConverter.TryWriteBytes(dib.AsSpan(4), bgra.Width);
        BitConverter.TryWriteBytes(dib.AsSpan(8), bgra.Height);
        BitConverter.TryWriteBytes(dib.AsSpan(12), (ushort)1);
        BitConverter.TryWriteBytes(dib.AsSpan(14), (ushort)32);
        BitConverter.TryWriteBytes(dib.AsSpan(20), stride * bgra.Height);
        var pixels = bgra.GetPixelSpan();
        for (var y = 0; y < bgra.Height; y++)
            pixels.Slice(y * bgra.RowBytes, stride).CopyTo(dib.AsSpan(40 + (bgra.Height - 1 - y) * stride));
        SetBytes(CfDib, dib);
    }
}
