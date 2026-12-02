using System.Globalization;
using System.Text.RegularExpressions;

namespace Islet.Core.Media;

public sealed record LyricLine(TimeSpan Time, string Text);

// Time-synced lyrics in LRC form: "[mm:ss.xx] line", several stamps per line allowed.
public sealed partial class Lyrics
{
    private Lyrics(IReadOnlyList<LyricLine> lines) => Lines = lines;

    public IReadOnlyList<LyricLine> Lines { get; }

    public static Lyrics? Parse(string? lrc)
    {
        if (string.IsNullOrWhiteSpace(lrc))
            return null;
        var lines = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var stamps = Stamp().Matches(raw);
            if (stamps.Count == 0)
                continue;
            var text = raw[(stamps[^1].Index + stamps[^1].Length)..].Trim();
            foreach (Match stamp in stamps)
            {
                var minutes = int.Parse(stamp.Groups[1].Value, CultureInfo.InvariantCulture);
                var seconds = double.Parse(stamp.Groups[2].Value, CultureInfo.InvariantCulture);
                lines.Add(new LyricLine(TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds), text));
            }
        }
        lines.Sort((a, b) => a.Time.CompareTo(b.Time));
        return lines.Count == 0 ? null : new Lyrics(lines);
    }

    // The line being sung at this position; empty lines (instrumental gaps) count, so the display clears.
    public LyricLine? LineAt(TimeSpan position)
    {
        LyricLine? current = null;
        foreach (var line in Lines)
        {
            if (line.Time > position)
                break;
            current = line;
        }
        return current;
    }

    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2}(?:\.\d{1,3})?)\]")]
    private static partial Regex Stamp();
}
