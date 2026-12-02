using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Islet.Core.Taskbar;
using ManagedShell.Common.Helpers;
using ManagedShell.ShellFolders;

namespace Islet.App.Taskbar;

// Icons load in the background; binding to the shell item picks them up when they arrive.
internal sealed record JumpRowView(string Name, string Target, ShellItem Item);

// Right-click on an icon: the app's recent files (when it has an AppUserModelID to look them up by),
// then open, pin or unpin on this bar, and close its windows.
internal sealed partial class TaskbarWindow
{
    private const string PinGlyph = "";
    private const string UnpinGlyph = "";

    private readonly List<ShellItem> _jumpIcons = [];
    private TaskButton? _jumpFor;

    private void InitJumpList() => JumpFlyout.Closed += (_, _) => ReleaseJumpIcons();

    private void OnTaskMenu(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement anchor || ButtonOf(sender) is not { } button)
            return;
        ClosePreview();
        foreach (var popup in Dismissable)
            popup.IsOpen = false;
        _jumpFor = button;
        var entry = button.Entry;

        ReleaseJumpIcons();
        var recent = AppIdOf(entry) is { } appId ? JumpLists.Recent(appId) : [];
        JumpRecent.ItemsSource = recent.Select(i => new JumpRowView(i.Name, i.Target, ShellItemFor(i))).ToList();
        JumpRecentSection.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        JumpRecentTitle.Text = Strings.Jump_Recent;

        JumpIcon.Source = button.Icon;
        JumpName.Text = AppName(entry, button.Title);
        var pinned = entry.Pin is not null;
        JumpPinGlyph.Text = pinned ? UnpinGlyph : PinGlyph;
        JumpPinText.Text = pinned ? Strings.Jump_Unpin : Strings.Jump_Pin;
        JumpClose.Visibility = entry.IsRunning ? Visibility.Visible : Visibility.Collapsed;
        JumpCloseText.Text = entry.Windows.Count == 1 ? Strings.Jump_CloseWindow : Loc.F(Strings.Jump_CloseAll, entry.Windows.Count);

        JumpFlyout.PlacementTarget = anchor;
        JumpFlyout.IsOpen = true;
    }

    private string? AppIdOf(TaskbarEntry entry)
    {
        if (entry.Pin is { } pin)
        {
            if (pin.AppUserModelId is { } own)
                return own;
            if (_pinAppIds.TryGetValue(pin.LinkPath, out var fromShortcut))
                return fromShortcut;
        }
        foreach (var open in entry.Windows)
        {
            if (JumpLists.ForWindow(open.Handle) is { } fromWindow)
                return fromWindow;
            if (FindWindow(open.Handle) is { IsUWP: true, AppUserModelID: { Length: > 0 } packaged })
                return packaged;
        }
        return null;
    }

    private string AppName(TaskbarEntry entry, string title)
    {
        if (entry.Pin is { } pin)
            return pin.Name;
        if (entry.Windows.Count > 0 && FindWindow(entry.Windows[0].Handle) is { IsUWP: false, WinFileName: { Length: > 0 } exe } && File.Exists(exe)
            && FileVersionInfo.GetVersionInfo(exe).FileDescription is { Length: > 0 } description)
            return description;
        return title;
    }

    private ShellItem ShellItemFor(JumpItem item)
    {
        var shell = new ShellItem(item.FilePath ?? item.Target);
        _jumpIcons.Add(shell);
        return shell;
    }

    private void ReleaseJumpIcons()
    {
        foreach (var item in _jumpIcons)
            item.Dispose();
        _jumpIcons.Clear();
    }

    private void OnJumpItem(object sender, RoutedEventArgs e)
    {
        JumpFlyout.IsOpen = false;
        if ((sender as FrameworkElement)?.DataContext is JumpRowView row)
            ShellHelper.StartProcess(row.Target);
    }

    private void OnJumpLaunch(object sender, RoutedEventArgs e)
    {
        JumpFlyout.IsOpen = false;
        if (_jumpFor is { } button)
            Launch(button.Entry);
    }

    private void OnJumpClose(object sender, RoutedEventArgs e)
    {
        JumpFlyout.IsOpen = false;
        foreach (var window in _jumpFor?.Entry.Windows ?? [])
            FindWindow(window.Handle)?.Close();
    }

    // Pins made here live in our layout file; unpinning a Windows pin only hides it on this bar.
    private void OnJumpPin(object sender, RoutedEventArgs e)
    {
        JumpFlyout.IsOpen = false;
        if (_jumpFor is not { } button)
            return;
        var layout = TaskbarLayoutStore.Current;
        var entry = button.Entry;
        if (entry.Pin is { } pin)
        {
            layout = _windowsPins.Any(p => p.LinkPath.Equals(pin.LinkPath, StringComparison.OrdinalIgnoreCase))
                ? layout with { HiddenPins = [.. layout.HiddenPins, pin.LinkPath] }
                : layout with { Pins = [.. layout.Pins.Where(p => !p.LinkPath.Equals(pin.LinkPath, StringComparison.OrdinalIgnoreCase))] };
        }
        else if (_windowsPins.FirstOrDefault(p => TaskbarModel.PinKey(p) == entry.Key && layout.HiddenPins.Contains(p.LinkPath, StringComparer.OrdinalIgnoreCase)) is { } hidden)
            layout = layout with { HiddenPins = [.. layout.HiddenPins.Where(h => !h.Equals(hidden.LinkPath, StringComparison.OrdinalIgnoreCase))] };
        else if (entry.Windows.Count > 0 && FindWindow(entry.Windows[0].Handle) is { } window)
        {
            var name = AppName(entry, button.Title);
            PinnedApp? added = window.IsUWP && window.AppUserModelID is { Length: > 0 } id
                ? new PinnedApp(name, @"shell:AppsFolder\" + id, null, id)
                : window.WinFileName is { Length: > 0 } exe ? new PinnedApp(name, exe, exe) : null;
            if (added is null)
                return;
            layout = layout with { Pins = [.. layout.Pins, added] };
        }
        TaskbarLayoutStore.Save(layout);
    }
}
