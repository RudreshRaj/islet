using Islet.Core.Taskbar;

namespace Islet.Core.Tests;

public class TaskbarTests
{
    private static readonly string Chrome = TaskbarModel.AppKey(@"C:\Apps\Chrome\chrome.exe");
    private static readonly string Code = TaskbarModel.AppKey(@"C:\Apps\Code\code.exe");

    [Fact]
    public void PinsComeFirstAndPickUpTheirWindows()
    {
        var pins = new[] { new PinnedApp("Chrome", @"C:\pins\Chrome.lnk", @"C:\APPS\Chrome\chrome.exe") };
        var windows = new[] { new OpenWindow(1, Code, false), new OpenWindow(2, Chrome, true), new OpenWindow(3, Code, false) };

        var entries = TaskbarModel.Build(pins, windows);

        Assert.Equal(2, entries.Count);
        Assert.Equal("Chrome", entries[0].Pin?.Name);
        Assert.True(entries[0].IsActive);
        Assert.Null(entries[1].Pin);
        Assert.Equal([1, 3], entries[1].Windows.Select(w => (int)w.Handle));
    }

    [Fact]
    public void PinWithoutWindowsIsNotRunningAndLaunches()
    {
        var entries = TaskbarModel.Build([new PinnedApp("Code", @"C:\pins\Code.lnk", @"C:\Apps\Code\code.exe")], []);

        Assert.False(entries[0].IsRunning);
        Assert.Equal(TaskClickKind.Launch, TaskbarModel.Click(entries[0]).Kind);
    }

    [Fact]
    public void DuplicatePinsAndUnknownWindowsAreDropped()
    {
        var pins = new[]
        {
            new PinnedApp("Chrome", @"C:\pins\Chrome.lnk", @"C:\Apps\Chrome\chrome.exe"),
            new PinnedApp("Chrome 2", @"C:\pins\Chrome 2.lnk", @"C:\Apps\Chrome\chrome.exe"),
        };
        var entries = TaskbarModel.Build(pins, [new OpenWindow(9, "", true)]);

        Assert.Single(entries);
    }

    [Fact]
    public void ClickMinimisesALoneActiveWindowAndCyclesSeveral()
    {
        var single = new TaskbarEntry(Code, null, [new OpenWindow(1, Code, true)]);
        Assert.Equal(new TaskClick(TaskClickKind.Minimize, 1), TaskbarModel.Click(single));

        var inactive = new TaskbarEntry(Code, null, [new OpenWindow(1, Code, false), new OpenWindow(2, Code, false)]);
        Assert.Equal(new TaskClick(TaskClickKind.Activate, 1), TaskbarModel.Click(inactive));

        var cycling = new TaskbarEntry(Code, null, [new OpenWindow(1, Code, false), new OpenWindow(2, Code, true)]);
        Assert.Equal(new TaskClick(TaskClickKind.Activate, 1), TaskbarModel.Click(cycling));
    }

    [Fact]
    public void PackagedAppsGroupByAppUserModelId()
    {
        Assert.Equal("aumid:microsoft.windowscalculator_8wekyb3d8bbwe!app",
            TaskbarModel.AppKey(@"C:\Windows\System32\ApplicationFrameHost.exe", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"));
    }

    [Fact]
    public void PinsFollowTheirOrderInTheFavoritesBlob()
    {
        var blob = new List<byte> { 0, 1, 2 };
        blob.AddRange(System.Text.Encoding.ASCII.GetBytes("xxFILEEX Zeta xx"));
        blob.Add(7);
        blob.AddRange(System.Text.Encoding.Unicode.GetBytes("Alpha.lnk"));
        blob.AddRange(System.Text.Encoding.Unicode.GetBytes("Mid.lnk"));

        var ordered = TaskbarModel.OrderPins(["Alpha", "Mid", "Zeta", "Missing"], [.. blob]);

        Assert.Equal(["Zeta", "Alpha", "Mid", "Missing"], ordered);
        Assert.Equal(["a", "B"], TaskbarModel.OrderPins(["B", "a"], null));
    }

    private static TaskbarEntry Entry(string key) => new(key, null, []);

    [Fact]
    public void SavedOrderWinsAndNewEntriesKeepTheirDefaultSlot()
    {
        var entries = new[] { Entry("a"), Entry("b"), Entry("new"), Entry("c") };

        var ordered = TaskbarModel.ApplyOrder(entries, ["c", "a", "b"]);

        Assert.Equal(["c", "a", "new", "b"], ordered.Select(e => e.Key));
        Assert.Same(entries, TaskbarModel.ApplyOrder(entries, []));
    }

    [Fact]
    public void MergeKeepsHiddenKeysNextToTheirOldNeighbour()
    {
        Assert.Equal(["b", "a", "c", "d"], TaskbarModel.MergeOrder(["a", "c", "b", "d"], ["b", "a", "d"]));
        Assert.Equal(["x", "b", "a"], TaskbarModel.MergeOrder(["x", "a", "b"], ["b", "a"]));
        Assert.Equal(3, TaskbarModel.MergeOrder(["a", "b", "c", "d"], ["d"], limit: 3).Count);
    }

    [Fact]
    public void LayoutHidesWindowsPinsAndAddsItsOwn()
    {
        var windowsPins = new[] { new PinnedApp("Chrome", @"C:\pins\Chrome.lnk", null), new PinnedApp("Code", @"C:\pins\Code.lnk", null) };
        var layout = new TaskbarLayout { HiddenPins = [@"c:\PINS\chrome.lnk"], Pins = [new PinnedApp("Notepad", "", null, "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App")] };

        var pins = TaskbarModel.ApplyPins(windowsPins, layout).ToList();

        Assert.Equal(["Code", "Notepad"], pins.Select(p => p.Name));
        Assert.Equal(TaskbarModel.AppKey(null, "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App"), TaskbarModel.PinKey(pins[1]));
    }
}
