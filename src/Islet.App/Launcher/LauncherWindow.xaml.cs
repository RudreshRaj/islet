using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Islet.App.Services;
using Islet.App.Settings;
using Islet.App.Taskbar;
using Islet.Core.Launcher;
using ManagedShell.ShellFolders;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Launcher;

internal sealed class LauncherRow(LaunchItem item, ShellItem? shell, string glyph, string subtitle, string kindLabel)
{
    public LaunchItem Item => item;
    public ShellItem? Shell => shell;
    public string Name => item.Kind == LaunchKind.Calculation ? "= " + item.Name : item.Name;
    public string Glyph => glyph;
    public string Subtitle => subtitle;
    public string KindLabel => kindLabel;
    public Visibility GlyphVisibility => shell is null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SubtitleVisibility => subtitle.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
}

// The search bar: apps, Settings pages and indexed files, ranked in Core; recent launches before anything is typed.
// It takes focus (unlike the island), so it can be typed into, and hides again when it loses it.
internal sealed partial class LauncherWindow : System.Windows.Window
{
    private const int MaxRows = 8;
    private const double Radius = 22;
    private static readonly string HistoryFile = Path.Combine(SettingsStore.Folder, "launcher.json");

    private readonly GlassWindow _glass;
    private readonly LaunchHistory _history = new();
    private readonly Dictionary<string, ShellItem> _icons = [];
    private readonly DispatcherTimer _fileDelay;
    private readonly DispatcherTimer _outsideClick;
    private CancellationTokenSource? _fileSearch;
    private IReadOnlyList<LaunchItem> _files = [];
    private string _filesFor = "";
    private System.Drawing.Rectangle _area;
    private readonly HWND _hwnd;
    private bool _mouseWasDown;

    private sealed record StoredLaunch(LaunchKind Kind, string Name, string Target, int Count, DateTimeOffset Last);

    public LauncherWindow()
    {
        TaskbarHost.EnsureCompositionQueue();
        _glass = new GlassWindow();
        InitializeComponent();
        LoadHistory();

        _fileDelay = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Input, (_, _) => _ = SearchFilesAsync(), Dispatcher) { IsEnabled = false };
        _outsideClick = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Input, (_, _) => CheckOutsideClick(), Dispatcher) { IsEnabled = false };
        Query.TextChanged += (_, _) => OnQueryChanged();
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => HideLauncher();
        Results.PreviewMouseLeftButtonUp += OnClick;
        // Deferred: resizing the window inside a layout pass re-enters the list's item generation and throws.
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(Place, System.Windows.Threading.DispatcherPriority.Render);
        DpiChanged += (_, _) => Place();
        AppCatalog.Changed += () => Dispatcher.BeginInvoke(() =>
        {
            if (IsVisible)
                Refresh(keepSelection: true);
        });

        _hwnd = new HWND(new WindowInteropHelper(this).EnsureHandle());
        new WindowInteropHelper(this).Owner = _glass.Handle;
        unsafe
        {
            var style = PInvoke.GetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
            PInvoke.SetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style | (nint)WINDOW_EX_STYLE.WS_EX_TOOLWINDOW);
            var corners = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND;
            PInvoke.DwmSetWindowAttribute(_hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, sizeof(DWM_WINDOW_CORNER_PREFERENCE));
        }
    }

    public void Toggle()
    {
        if (IsVisible)
            HideLauncher();
        else
            Open();
    }

    public void OpenWith(string query)
    {
        Open();
        Query.Text = query;
        Query.CaretIndex = query.Length;
    }

    public void HideLauncher()
    {
        if (!IsVisible)
            return;
        _fileSearch?.Cancel();
        _fileDelay.Stop();
        _outsideClick.Stop();
        Hide();
        _glass.Place(0, 0, 1, 1, 0, false);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        HideLauncher();
    }

    private void Open()
    {
        PInvoke.GetCursorPos(out var cursor);
        _area = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(cursor.X, cursor.Y)).WorkingArea;
        AppCatalog.Refresh();
        Query.Text = "";
        Refresh();
        Place();
        Show();
        Place();
        BringToFront();
        Activate();
        Query.Focus();
        Keyboard.Focus(Query);
        _mouseWasDown = true;
        _outsideClick.Start();
    }

    // The shortcut arrives while another app is in front; joining its input queue lets us take the foreground.
    private void BringToFront()
    {
        var foreground = PInvoke.GetForegroundWindow();
        var theirs = PInvoke.GetWindowThreadProcessId(foreground);
        var ours = PInvoke.GetCurrentThreadId();
        var attached = theirs != 0 && theirs != ours && PInvoke.AttachThreadInput(ours, theirs, true);
        PInvoke.BringWindowToTop(_hwnd);
        PInvoke.SetForegroundWindow(_hwnd);
        if (attached)
            PInvoke.AttachThreadInput(ours, theirs, false);
    }

    // Centred on the display under the cursor, a fifth of the way down, so results grow downwards without moving the box.
    private void Place()
    {
        if (_hwnd.IsNull || _area.IsEmpty)
            return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var width = (int)Math.Ceiling(Width * scale);
        var height = (int)Math.Ceiling((ActualHeight > 0 ? ActualHeight : 74) * scale);
        var x = _area.Left + (_area.Width - width) / 2;
        var y = _area.Top + _area.Height / 5;
        _glass.Place(x, y, width, height, (float)(Radius * scale), IsVisible);
        PInvoke.SetWindowPos(_hwnd, new HWND(-1), x, y, 0, 0, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE);
    }

    private void OnQueryChanged()
    {
        var query = Query.Text.Trim();
        Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _fileSearch?.Cancel();
        _fileDelay.Stop();
        if (query.Length >= 2)
            _fileDelay.Start();
        Refresh();
    }

    private async Task SearchFilesAsync()
    {
        _fileDelay.Stop();
        var query = Query.Text.Trim();
        using var search = new CancellationTokenSource();
        _fileSearch = search;
        try
        {
            var files = await FileSearch.FindAsync(query, search.Token);
            if (search.IsCancellationRequested)
                return;
            _files = files;
            _filesFor = query;
            Refresh(keepSelection: true);
        }
        catch (OperationCanceledException)
        {
            // A newer query replaced this one.
        }
        finally
        {
            if (_fileSearch == search)
                _fileSearch = null;
        }
    }

    // Files arrive after the apps; keepSelection stops them from moving the highlight away from what the user picked.
    private void Refresh(bool keepSelection = false)
    {
        var query = Query.Text.Trim();
        IReadOnlyList<LaunchItem> items;
        string? section = null;
        string? message = null;
        if (query.Length == 0)
        {
            items = [.. _history.Recent(LaunchHistory.Capacity).Where(StillThere).Take(MaxRows)];
            if (items.Count > 0)
                section = Strings.Launcher_Recent;
            else
                message = Strings.Launcher_EmptyRecent;
        }
        else
        {
            var calculation = Calculator.TryEvaluate(query, out var value)
                ? new LaunchItem(LaunchKind.Calculation, Calculator.Format(value), value.ToString("0.##########", CultureInfo.CurrentCulture), query)
                : null;
            var pool = AppCatalog.Apps.Concat(SettingsPages.All).Concat(_files);
            var ranked = LaunchRanking.Rank(query, pool, _history, DateTimeOffset.Now, calculation is null ? MaxRows : MaxRows - 1);
            items = calculation is null ? ranked : [calculation, .. ranked];
            if (items.Count == 0)
                message = query.Length >= 2 && _filesFor != query ? Strings.Launcher_Searching : Loc.F(Strings.Launcher_NoResults, query);
        }

        var selectedKey = (Results.SelectedItem as LauncherRow)?.Item.Key;
        if (_icons.Count > 400)
        {
            foreach (var icon in _icons.Values)
                icon.Dispose();
            _icons.Clear();
        }
        var rows = items.Select(ToRow).ToList();
        Results.ItemsSource = rows;
        var kept = keepSelection ? rows.FindIndex(r => r.Item.Key == selectedKey) : -1;
        Results.SelectedIndex = rows.Count == 0 ? -1 : Math.Max(0, kept);

        SectionTitle.Text = section ?? "";
        SectionTitle.Visibility = section is null ? Visibility.Collapsed : Visibility.Visible;
        Message.Text = message ?? "";
        Message.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        Results.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ResultsArea.Visibility = Visibility.Visible;
    }

    private bool StillThere(LaunchItem item) => item.Kind switch
    {
        LaunchKind.File => File.Exists(item.Target),
        LaunchKind.Folder => Directory.Exists(item.Target),
        LaunchKind.App => AppCatalog.Apps.Count == 0 || AppCatalog.Apps.Any(a => a.Target == item.Target),
        _ => true,
    };

    private LauncherRow ToRow(LaunchItem item) => item.Kind switch
    {
        LaunchKind.App => new(item, ShellIcon(AppCatalog.ShellPath(item.Target)), "", "", Strings.Launcher_KindApp),
        LaunchKind.Folder => new(item, ShellIcon(item.Target), "", item.Detail ?? FileSearch.ShortPath(Path.GetDirectoryName(item.Target) ?? ""), Strings.Launcher_KindFolder),
        LaunchKind.File => new(item, ShellIcon(item.Target), "", item.Detail ?? FileSearch.ShortPath(Path.GetDirectoryName(item.Target) ?? ""), Strings.Launcher_KindFile),
        LaunchKind.Setting => new(item, null, "", "", Strings.Launcher_KindSetting),
        _ => new(item, null, "", item.Detail ?? "", Strings.Launcher_KindCalculation),
    };

    // Icons load in the background; the row's binding picks them up when they arrive.
    private ShellItem ShellIcon(string path)
    {
        if (!_icons.TryGetValue(path, out var item))
            _icons[path] = item = new ShellItem(path);
        return item;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var rows = Results.Items.Count;
        switch (e.Key)
        {
            case Key.Escape when Query.Text.Length > 0:
                Query.Text = "";
                break;
            case Key.Escape:
                HideLauncher();
                break;
            case Key.Down when rows > 0:
                Results.SelectedIndex = (Results.SelectedIndex + 1) % rows;
                break;
            case Key.Up when rows > 0:
                Results.SelectedIndex = (Results.SelectedIndex - 1 + rows) % rows;
                break;
            case Key.Enter when Results.SelectedItem is LauncherRow row:
                Launch(row.Item, reveal: (Keyboard.Modifiers & ModifierKeys.Control) != 0);
                break;
            case Key.Tab:
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Results, source) is ListBoxItem { DataContext: LauncherRow row })
            Launch(row.Item, reveal: (Keyboard.Modifiers & ModifierKeys.Control) != 0);
    }

    private void CheckOutsideClick()
    {
        var down = PInvoke.GetAsyncKeyState(0x01) < 0 || PInvoke.GetAsyncKeyState(0x02) < 0;
        var pressed = down && !_mouseWasDown;
        _mouseWasDown = down;
        if (!pressed)
            return;
        PInvoke.GetCursorPos(out var cursor);
        PInvoke.GetWindowRect(_hwnd, out var rect);
        if (cursor.X < rect.left || cursor.X >= rect.right || cursor.Y < rect.top || cursor.Y >= rect.bottom)
            HideLauncher();
    }

    private void Launch(LaunchItem item, bool reveal)
    {
        HideLauncher();
        try
        {
            switch (item.Kind)
            {
                case LaunchKind.Calculation:
                    Clipboard.SetText(item.Target);
                    return;
                case LaunchKind.App:
                    AppCatalog.Open(item.Target);
                    break;
                case LaunchKind.File or LaunchKind.Folder when reveal:
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.Target}\"") { UseShellExecute = true });
                    break;
                default:
                    Process.Start(new ProcessStartInfo(item.Target) { UseShellExecute = true });
                    break;
            }
            _history.Record(item, DateTimeOffset.Now);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            CrashLog.Write("launcher", e.Message);
            _history.Forget(item);
        }
        SaveHistory();
    }

    private void LoadHistory()
    {
        try
        {
            if (File.Exists(HistoryFile) && JsonSerializer.Deserialize<List<StoredLaunch>>(File.ReadAllText(HistoryFile)) is { } stored)
                _history.Restore(stored.Select(s => new LaunchUse(s.Kind, s.Name, s.Target, s.Count, s.Last)));
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            // Starts with an empty history; the next launch writes a fresh file.
        }
    }

    private void SaveHistory()
    {
        try
        {
            File.WriteAllText(HistoryFile, JsonSerializer.Serialize(_history.Uses.Select(u => new StoredLaunch(u.Kind, u.Name, u.Target, u.Count, u.Last)).ToList()));
        }
        catch (IOException)
        {
            // Not worth interrupting a launch; the next one saves again.
        }
    }
}
