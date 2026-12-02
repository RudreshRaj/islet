using Islet.Core.Media;

namespace Islet.Core.Tests;

public class LyricsTests
{
    private const string Lrc = "[ar:Someone]\n[00:01.50] First line\n[00:04.00]\n[00:05.25][00:20.00] Chorus\n[00:09.10] Second line\n";

    [Fact]
    public void ParsesStampsIncludingRepeatsAndSortsThem()
    {
        var lyrics = Lyrics.Parse(Lrc)!;
        Assert.Equal(["First line", "", "Chorus", "Second line", "Chorus"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal(TimeSpan.FromSeconds(5.25), lyrics.Lines[2].Time);
    }

    [Fact]
    public void FindsTheCurrentLine()
    {
        var lyrics = Lyrics.Parse(Lrc)!;
        Assert.Null(lyrics.LineAt(TimeSpan.FromSeconds(1)));
        Assert.Equal("First line", lyrics.LineAt(TimeSpan.FromSeconds(2))?.Text);
        Assert.Equal("", lyrics.LineAt(TimeSpan.FromSeconds(4.5))?.Text);
        Assert.Equal("Chorus", lyrics.LineAt(TimeSpan.FromSeconds(30))?.Text);
    }

    [Fact]
    public void EmptyOrUnsyncedTextHasNoLyrics()
    {
        Assert.Null(Lyrics.Parse(""));
        Assert.Null(Lyrics.Parse("just words\nno stamps"));
    }
}
