using Islet.Core.Clipboard;
using Islet.Core.Island;

namespace Islet.Core.Tests;

public class ClipboardTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("hello world", ClipKind.Text)]
    [InlineData("https://example.com/a?b=1", ClipKind.Link)]
    [InlineData("#ff8800", ClipKind.Colour)]
    [InlineData("rgba(10, 20, 30, 0.5)", ClipKind.Colour)]
    [InlineData(@"C:\Users\me\Documents\report final.pdf", ClipKind.Path)]
    [InlineData(@"\\server\share\file.txt", ClipKind.Path)]
    [InlineData("if (x) {\n    return y;\n}", ClipKind.Code)]
    [InlineData("def f():\n    return 1", ClipKind.Code)]
    [InlineData("line one\nline two", ClipKind.Text)]
    [InlineData("see https://example.com", ClipKind.Text)]
    public void Classifies_text(string text, ClipKind kind)
    {
        Assert.Equal(kind, ClipClassifier.Classify(text));
    }

    [Fact]
    public void Preview_is_a_single_trimmed_line()
    {
        var item = ClipItem.FromText("  first\n\n   second\tthird  ", Now);

        Assert.Equal("first second third", item.Preview);
    }

    [Fact]
    public void Duplicate_moves_to_top()
    {
        var history = new ClipboardHistory();
        history.Add(ClipItem.FromText("a", Now));
        history.Add(ClipItem.FromText("b", Now));
        history.Add(ClipItem.FromText("a", Now));

        Assert.Equal(["a", "b"], history.Items.Select(i => i.Text));
    }

    [Fact]
    public void Pinned_items_stay_on_top_and_survive_clear()
    {
        var history = new ClipboardHistory();
        history.Add(ClipItem.FromText("a", Now));
        history.Add(ClipItem.FromText("b", Now));
        history.TogglePin(1);
        history.Add(ClipItem.FromText("c", Now));

        Assert.Equal(["a", "c", "b"], history.Items.Select(i => i.Text));
        Assert.True(history.Items[0].Pinned);

        history.ClearUnpinned();
        Assert.Equal(["a"], history.Items.Select(i => i.Text));
    }

    [Fact]
    public void Copying_a_pinned_item_again_keeps_it_pinned()
    {
        var history = new ClipboardHistory();
        history.Add(ClipItem.FromText("a", Now));
        history.TogglePin(0);
        history.Add(ClipItem.FromText("b", Now));
        history.Add(ClipItem.FromText("a", Now));

        Assert.True(history.Items.Single(i => i.Text == "a").Pinned);
        Assert.Equal("a", history.Items[0].Text);
    }

    [Fact]
    public void History_is_capped_and_keeps_pins()
    {
        var history = new ClipboardHistory();
        history.Add(ClipItem.FromText("keep", Now));
        history.TogglePin(0);
        for (var i = 0; i < ClipboardHistory.MaxItems + 10; i++)
            history.Add(ClipItem.FromText($"t{i}", Now));

        Assert.Equal(ClipboardHistory.MaxItems, history.Items.Count);
        Assert.Equal("keep", history.Items[0].Text);
        Assert.Equal($"t{ClipboardHistory.MaxItems + 9}", history.Items[1].Text);
    }

    [Fact]
    public void Images_are_capped_separately()
    {
        var history = new ClipboardHistory();
        for (var i = 0; i < ClipboardHistory.MaxImages + 3; i++)
            history.Add(ClipItem.FromImage([(byte)i, 1, 2], 10, 10, Now));

        Assert.Equal(ClipboardHistory.MaxImages, history.Items.Count(i => i.Kind == ClipKind.Image));
    }

    [Fact]
    public void Shelf_ignores_duplicates_and_caps()
    {
        var shelf = new FileShelf();

        Assert.Equal(2, shelf.Add([@"C:\a.txt", @"C:\b.txt", @"c:\A.TXT"]));
        Assert.Equal(FileShelf.MaxFiles - 2, shelf.Add(Enumerable.Range(0, 50).Select(i => $@"C:\f{i}")));
        Assert.Equal(FileShelf.MaxFiles, shelf.Files.Count);
    }

    [Fact]
    public void Clipboard_rows_and_pins_hit_test_with_scroll()
    {
        var shape = IslandLayout.For(IslandMode.Expanded, IslandPanel.Clipboard);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        var row = IslandLayout.ClipRow(island, 1);
        var pin = IslandLayout.ClipPin(row);

        Assert.Equal(new IslandHit(HitKind.ClipRow, 4), IslandLayout.HitTest(island, IslandPanel.Clipboard, row.X + 20f, row.CenterY, false, 10, scroll: 3));
        Assert.Equal(new IslandHit(HitKind.ClipPin, 4), IslandLayout.HitTest(island, IslandPanel.Clipboard, pin.CenterX, pin.CenterY, false, 10, scroll: 3));
        Assert.Null(IslandLayout.HitTest(island, IslandPanel.Clipboard, row.X + 20f, row.CenterY, false, itemCount: 1, scroll: 0));
    }

    [Fact]
    public void Tabs_switch_panels_from_any_panel()
    {
        var shape = IslandLayout.For(IslandMode.Expanded, IslandPanel.Shelf);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        var tab = IslandLayout.Tab(island, IslandPanel.Clipboard);

        Assert.Equal(new IslandHit(HitKind.Tab, Panel: IslandPanel.Clipboard), IslandLayout.HitTest(island, IslandPanel.Shelf, tab.CenterX, tab.CenterY, false, 0, 0));
    }

    [Fact]
    public void Media_title_stays_clear_of_tabs()
    {
        var shape = IslandLayout.For(IslandMode.Expanded);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);

        Assert.True(IslandLayout.TitleArea(island).Y >= IslandLayout.Tab(island, IslandPanel.Media).Bottom);
    }

    [Fact]
    public void Pinned_panel_stays_open_and_resets_to_media_on_close()
    {
        var island = new IslandController();
        var now = TimeSpan.FromSeconds(1);

        island.Pin(IslandPanel.Clipboard, now);
        Assert.Equal(IslandMode.Expanded, island.Mode);
        Assert.Equal(IslandPanel.Clipboard, island.Panel);

        island.Unpin(now);
        Assert.Equal(IslandMode.Idle, island.Mode);
        Assert.Equal(IslandPanel.Media, island.Panel);
    }

    [Fact]
    public void Every_control_tile_is_hittable_and_inside_the_island()
    {
        var shape = IslandLayout.For(IslandMode.Expanded, IslandPanel.Controls);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        foreach (var tile in Enum.GetValues<Controls.QuickTile>())
        {
            var rect = IslandLayout.TileRect(island, (int)tile);
            Assert.Equal(new IslandHit(HitKind.Tile, (int)tile), IslandLayout.HitTest(island, IslandPanel.Controls, rect.CenterX, rect.CenterY, false, 0, 0));
            Assert.True(rect.Bottom < island.Bottom - 20f, tile.ToString());
        }
    }

    [Fact]
    public void Power_mode_cycles_and_labels()
    {
        var state = new Controls.ControlsState(Power: Controls.PowerMode.Balanced, WifiOn: true);

        Assert.Equal(Controls.PowerMode.Performance, Controls.ControlsState.Next(Controls.PowerMode.Balanced));
        Assert.Equal(Controls.PowerMode.Efficiency, Controls.ControlsState.Next(Controls.PowerMode.Performance));
        Assert.Equal("Balanced", state.Label(Controls.QuickTile.PowerMode));
        Assert.True(state.IsActive(Controls.QuickTile.Wifi));
        Assert.False(state.IsAvailable(Controls.QuickTile.Bluetooth));
    }

    [Fact]
    public void Expanded_panels_fit_canvas()
    {
        foreach (var panel in Enum.GetValues<IslandPanel>())
        {
            var shape = IslandLayout.For(IslandMode.Expanded, panel);
            Assert.True(shape.Height + IslandLayout.TopMargin <= IslandLayout.CanvasHeight, panel.ToString());
        }
    }

    [Fact]
    public void SearchMatchesEveryWordInTextFilesOrKind()
    {
        var now = DateTimeOffset.UnixEpoch;
        var items = new[]
        {
            ClipItem.FromText("npm run dev:clean", now),
            ClipItem.FromText("https://github.com/notch", now),
            ClipItem.FromFiles([@"C:\work\report.pdf"], now),
            ClipItem.FromImage([1, 2, 3], 10, 10, now),
        };
        Assert.Equal([0], ClipboardSearch.Matches(items, "RUN dev"));
        Assert.Equal([1], ClipboardSearch.Matches(items, "link"));
        Assert.Equal([2], ClipboardSearch.Matches(items, "work report"));
        Assert.Equal([3], ClipboardSearch.Matches(items, "image"));
        Assert.Equal([0, 1, 2, 3], ClipboardSearch.Matches(items, "  "));
        Assert.Empty(ClipboardSearch.Matches(items, "zzz"));
    }
}
