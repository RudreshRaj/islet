using System.Text.RegularExpressions;

namespace Islet.Core.Clipboard;

public enum ClipKind
{
    Text,
    Link,
    Colour,
    Path,
    Code,
    Image,
    Files,
}

// Image holds PNG bytes; Text is the preview label for images and files.
public sealed record ClipItem(ClipKind Kind, string Text, DateTimeOffset CopiedAt, byte[]? Image = null, IReadOnlyList<string>? Files = null, bool Pinned = false)
{
    public static ClipItem FromText(string text, DateTimeOffset now) => new(ClipClassifier.Classify(text), text, now);

    public static ClipItem FromFiles(IReadOnlyList<string> files, DateTimeOffset now) =>
        new(ClipKind.Files, files.Count == 1 ? System.IO.Path.GetFileName(files[0]) : UiText.Format("Clip_Files", "{0} files", files.Count), now, Files: files);

    public static ClipItem FromImage(byte[] png, int width, int height, DateTimeOffset now) =>
        new(ClipKind.Image, UiText.Format("Clip_Image", "Image {0} × {1}", width, height), now, Image: png);

    public string Preview => Kind switch
    {
        ClipKind.Files when Files is { Count: > 1 } files => UiText.Format("Clip_FilesList", "{0} files: {1}", files.Count, string.Join(", ", files.Take(3).Select(System.IO.Path.GetFileName))),
        _ => ClipClassifier.SingleLine(Text, 160),
    };

    // Same content copied twice should move the existing entry to the top, not add a duplicate.
    public string Key => Kind switch
    {
        ClipKind.Image => $"img:{Image?.Length}:{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Image ?? []))}",
        ClipKind.Files => "files:" + string.Join('|', Files ?? []),
        _ => "text:" + Text,
    };
}

public static partial class ClipClassifier
{
    public static ClipKind Classify(string text)
    {
        var t = text.Trim();
        if (t.Length == 0)
            return ClipKind.Text;
        if (ColourPattern().IsMatch(t))
            return ClipKind.Colour;
        if (!t.Contains('\n') && !t.Contains(' ') && Uri.TryCreate(t, UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" or "ftp" or "mailto")
            return ClipKind.Link;
        if (!t.Contains('\n') && PathPattern().IsMatch(t))
            return ClipKind.Path;
        if (LooksLikeCode(t))
            return ClipKind.Code;
        return ClipKind.Text;
    }

    public static string SingleLine(string text, int max)
    {
        var line = WhitespacePattern().Replace(text, " ").Trim();
        return line.Length <= max ? line : line[..max] + "…";
    }

    private static bool LooksLikeCode(string t)
    {
        var lines = t.Split('\n');
        if (lines.Length < 2)
            return false;
        var signals = 0;
        foreach (var line in lines)
        {
            var l = line.TrimEnd('\r');
            if (l.StartsWith("    ", StringComparison.Ordinal) || l.StartsWith('\t'))
                signals++;
            var trimmed = l.TrimEnd();
            if (trimmed.EndsWith(';') || trimmed.EndsWith('{') || trimmed.EndsWith('}') || trimmed.Contains("=>") || trimmed.EndsWith("):"))
                signals++;
        }
        return signals >= 2;
    }

    [GeneratedRegex(@"^(#([0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})|(rgb|rgba|hsl|hsla)\([^)]*\))$")]
    private static partial Regex ColourPattern();

    [GeneratedRegex(@"^([a-zA-Z]:\\|\\\\[^\\]+\\)[^<>""|?*]*$")]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
