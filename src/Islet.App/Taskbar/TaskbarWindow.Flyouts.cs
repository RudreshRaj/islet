using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Islet.App.Services;
using Islet.Core.Controls;
using ManagedShell.Common.Helpers;
using NAudio.CoreAudioApi;

namespace Islet.App.Taskbar;

// Windows anchors its own Quick Settings and calendar to where its taskbar's tray would be (the far right),
// so the pill opens its own flyouts right above the button instead.
internal sealed partial class TaskbarWindow
{
    private static readonly Brush TileOff = Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    private static readonly Brush TileOn = Frozen(Color.FromRgb(0x5C, 0xC8, 0xFF));
    private static readonly Brush InkOn = Frozen(Color.FromRgb(0x0B, 0x1B, 0x26));
    private static readonly Brush InkOff = Frozen(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF));
    private static readonly Brush DimInk = Frozen(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));

    private QuickControlsService? _controls;
    private MMDeviceEnumerator? _devices;
    private DispatcherTimer? _brightnessThrottle;
    private int? _pendingBrightness;
    private bool _updatingSliders;
    private DateTime _month = DateTime.Today;
    private DispatcherTimer? _dismiss;
    private bool _mouseWasDown;

    private bool AnyFlyoutOpen => Overflow.IsOpen || QuickFlyout.IsOpen || CalendarFlyout.IsOpen || JumpFlyout.IsOpen || Previews.IsOpen;

    private Popup[] Dismissable => [Overflow, QuickFlyout, CalendarFlyout, JumpFlyout];

    private void InitFlyouts()
    {
        if (IsPrimary)
        {
            _controls = new QuickControlsService(action => Dispatcher.BeginInvoke(action), () => Dispatcher.BeginInvoke(RefreshTiles));
            _ = _controls.StartAsync();
        }
        _brightnessThrottle = new DispatcherTimer(TimeSpan.FromMilliseconds(90), DispatcherPriority.Background, (_, _) => ApplyBrightness(), Dispatcher) { IsEnabled = false };
        // The bar never takes focus, so WPF's own "click outside closes the popup" does not see clicks in other
        // apps; watch the mouse buttons while a flyout is open instead.
        _dismiss = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Input, (_, _) => DismissOnOutsideClick(), Dispatcher) { IsEnabled = false };
        foreach (var popup in Dismissable)
        {
            popup.Opened += (_, _) =>
            {
                CenterOver(popup);
                _mouseWasDown = true;
                _dismiss.Start();
            };
            popup.Closed += (_, _) =>
            {
                if (!Dismissable.Any(p => p.IsOpen))
                    _dismiss.Stop();
            };
        }
    }

    private void DisposeFlyouts()
    {
        _dismiss?.Stop();
        _brightnessThrottle?.Stop();
        _controls?.Dispose();
        _devices?.Dispose();
    }

    private void DismissOnOutsideClick()
    {
        var down = (global::Windows.Win32.PInvoke.GetAsyncKeyState(0x01) & 0x8000) != 0
            || (global::Windows.Win32.PInvoke.GetAsyncKeyState(0x02) & 0x8000) != 0;
        var pressed = down && !_mouseWasDown;
        _mouseWasDown = down;
        if (!pressed)
            return;
        global::Windows.Win32.PInvoke.GetCursorPos(out var cursor);
        var point = new Point(cursor.X, cursor.Y);
        if (ScreenBounds(Pill).Contains(point))
            return;
        foreach (var popup in Dismissable)
        {
            if (popup.IsOpen && popup.Child is FrameworkElement child && ScreenBounds(child).Contains(point))
                return;
        }
        foreach (var popup in Dismissable)
            popup.IsOpen = false;
    }

    private static Rect ScreenBounds(FrameworkElement element)
    {
        if (PresentationSource.FromVisual(element) is null)
            return Rect.Empty;
        var topLeft = element.PointToScreen(new Point(0, 0));
        var bottomRight = element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight));
        return new Rect(topLeft, bottomRight);
    }

    private static void CenterOver(Popup popup)
    {
        if (popup.PlacementTarget is FrameworkElement target && popup.Child is FrameworkElement child)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            popup.HorizontalOffset = (target.ActualWidth - child.DesiredSize.Width) / 2;
        }
    }

    // Quick settings

    private void OnQuickSettings(object sender, RoutedEventArgs e)
    {
        CalendarFlyout.IsOpen = false;
        QuickFlyout.IsOpen = !QuickFlyout.IsOpen;
    }

    private void OnQuickOpened(object? sender, EventArgs e)
    {
        ShowQuickMain();
        _controls?.Refresh();
        RefreshTiles();
        RefreshSliders();
        _ = RefreshDevicesAsync();
    }

    private async Task RefreshDevicesAsync()
    {
        var devices = await DeviceBatteryService.QueryAsync();
        DeviceList.ItemsSource = devices;
        DevicesSection.Visibility = devices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private MMDevice? Endpoint(DataFlow flow, Role role)
    {
        _devices ??= new MMDeviceEnumerator();
        try
        {
            return _devices.GetDefaultAudioEndpoint(flow, role);
        }
        catch (COMException)
        {
            return null;
        }
    }

    private ControlsState CurrentControls()
    {
        using var speakers = Endpoint(DataFlow.Render, Role.Multimedia);
        using var microphone = Endpoint(DataFlow.Capture, Role.Communications);
        return (_controls?.State ?? new ControlsState()) with
        {
            SpeakerMuted = speakers?.AudioEndpointVolume.Mute ?? false,
            MicrophoneMuted = microphone?.AudioEndpointVolume.Mute ?? false,
        };
    }

    private void RefreshTiles()
    {
        if (!QuickFlyout.IsOpen)
            return;
        var state = CurrentControls();
        QuickTile[] shown = [QuickTile.Wifi, QuickTile.Bluetooth, QuickTile.PowerMode, QuickTile.Speaker, QuickTile.Microphone, QuickTile.NightLight];
        Tiles.ItemsSource = shown.Select(tile =>
        {
            var available = state.IsAvailable(tile);
            var active = available && (tile == QuickTile.PowerMode ? state.Power is not PowerMode.Balanced : state.IsActive(tile));
            var label = tile == QuickTile.Wifi && state.WifiOn == true && state.Network is { Length: > 0 } network ? network
                : available ? state.Label(tile) : Strings.Common_Unavailable;
            return new TileView(tile, Glyph(tile, state), label, active ? TileOn : TileOff, active ? InkOn : InkOff, available ? 1 : 0.45);
        }).ToList();

        var footer = new List<string>();
        if (BatteryText() is { } battery)
            footer.Add(battery);
        footer.Add(state.Network is { Length: > 0 } name ? name : Strings.Common_NotConnected);
        FooterText.Text = string.Join("   ·   ", footer);
    }

    private static string Glyph(QuickTile tile, ControlsState state) => tile switch
    {
        QuickTile.Wifi => state.WifiOn == true ? "" : "",
        QuickTile.Bluetooth => "",
        QuickTile.PowerMode => "",
        QuickTile.Speaker => state.SpeakerMuted ? "" : "",
        QuickTile.Microphone => state.MicrophoneMuted ? "" : "",
        QuickTile.NightLight => "",
        _ => "",
    };

    private unsafe string? BatteryText()
    {
        global::Windows.Win32.System.Power.SYSTEM_POWER_STATUS power;
        if (!global::Windows.Win32.PInvoke.GetSystemPowerStatus(&power) || power.BatteryFlag == 128 || power.BatteryLifePercent > 100)
            return null;
        return power.ACLineStatus == 1 ? Loc.F(Strings.Common_BatteryCharging, power.BatteryLifePercent) : Loc.F(Strings.Common_Battery, power.BatteryLifePercent);
    }

    private void OnTile(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not TileView tile || _controls is null || tile.Opacity < 1)
            return;
        switch (tile.Tile)
        {
            case QuickTile.Wifi or QuickTile.Bluetooth:
                _ = _controls.ToggleRadioAsync(tile.Tile);
                break;
            case QuickTile.PowerMode:
                _controls.CyclePowerMode();
                break;
            case QuickTile.Speaker:
                ToggleMute(DataFlow.Render, Role.Multimedia);
                break;
            case QuickTile.Microphone:
                ToggleMute(DataFlow.Capture, Role.Communications);
                break;
            case QuickTile.NightLight:
                QuickFlyout.IsOpen = false;
                QuickControlsService.OpenNightLightSettings();
                return;
        }
        RefreshTiles();
        RefreshSliders();
    }

    private void ToggleMute(DataFlow flow, Role role)
    {
        using var device = Endpoint(flow, role);
        if (device is not null)
            device.AudioEndpointVolume.Mute = !device.AudioEndpointVolume.Mute;
    }

    private void RefreshSliders()
    {
        _updatingSliders = true;
        using (var speakers = Endpoint(DataFlow.Render, Role.Multimedia))
        {
            var level = speakers is null ? 0 : (int)Math.Round(speakers.AudioEndpointVolume.MasterVolumeLevelScalar * 100);
            var muted = speakers?.AudioEndpointVolume.Mute ?? false;
            VolumeSlider.Value = level;
            VolumeText.Text = $"{level}";
            VolumeGlyph.Text = muted || level == 0 ? "" : level < 34 ? "" : level < 67 ? "" : "";
            VolumeSlider.IsEnabled = speakers is not null;
            var apps = speakers is null ? [] : AppVolume.Active(speakers);
            AppVolumes.ItemsSource = apps;
            AppVolumesSection.Visibility = apps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        _updatingSliders = false;
        _ = RefreshBrightnessAsync();
    }

    // DDC/CI reads take up to a few hundred milliseconds, so the row fills in after the flyout opens.
    private async Task RefreshBrightnessAsync()
    {
        var brightness = await DisplayBrightness.ReadAsync(BrightnessMonitor);
        _ = Dispatcher.BeginInvoke(() =>
        {
            _updatingSliders = true;
            BrightnessRow.Visibility = brightness is null ? Visibility.Collapsed : Visibility.Visible;
            if (brightness is { } value)
            {
                BrightnessSlider.Value = value;
                BrightnessText.Text = $"{value}";
            }
            _updatingSliders = false;
        });
    }

    private global::Windows.Win32.Graphics.Gdi.HMONITOR BrightnessMonitor =>
        global::Windows.Win32.PInvoke.MonitorFromWindow(new global::Windows.Win32.Foundation.HWND(new System.Windows.Interop.WindowInteropHelper(this).Handle), global::Windows.Win32.Graphics.Gdi.MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingSliders)
            return;
        using var speakers = Endpoint(DataFlow.Render, Role.Multimedia);
        if (speakers is null)
            return;
        var level = (int)Math.Round(e.NewValue);
        speakers.AudioEndpointVolume.MasterVolumeLevelScalar = level / 100f;
        if (speakers.AudioEndpointVolume.Mute && level > 0)
            speakers.AudioEndpointVolume.Mute = false;
        VolumeText.Text = $"{level}";
        VolumeGlyph.Text = level == 0 ? "" : level < 34 ? "" : level < 67 ? "" : "";
    }

    private void OnMuteClick(object sender, MouseButtonEventArgs e)
    {
        ToggleMute(DataFlow.Render, Role.Multimedia);
        RefreshTiles();
        RefreshSliders();
    }

    // While dragging only the latest value is sent; DisplayBrightness coalesces again on its queue.
    private void OnBrightnessChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingSliders)
            return;
        _pendingBrightness = (int)Math.Round(e.NewValue);
        BrightnessText.Text = $"{_pendingBrightness}";
        if (_brightnessThrottle is { IsEnabled: false })
            _brightnessThrottle.Start();
    }

    private void ApplyBrightness()
    {
        _brightnessThrottle?.Stop();
        if (_pendingBrightness is not { } level)
            return;
        _pendingBrightness = null;
        DisplayBrightness.Set(BrightnessMonitor, level);
    }

    private void OnWindowsQuickSettings(object sender, RoutedEventArgs e)
    {
        QuickFlyout.IsOpen = false;
        ShellHelper.ShowActionCenter();
    }

    // Calendar

    private void OnClock(object sender, RoutedEventArgs e)
    {
        QuickFlyout.IsOpen = false;
        if (!CalendarFlyout.IsOpen)
        {
            _month = DateTime.Today;
            BuildCalendar();
        }
        CalendarFlyout.IsOpen = !CalendarFlyout.IsOpen;
    }

    private void OnPreviousMonth(object sender, RoutedEventArgs e)
    {
        _month = _month.AddMonths(-1);
        BuildCalendar();
    }

    private void OnNextMonth(object sender, RoutedEventArgs e)
    {
        _month = _month.AddMonths(1);
        BuildCalendar();
    }

    private void OnNotifications(object sender, RoutedEventArgs e)
    {
        CalendarFlyout.IsOpen = false;
        ShellHelper.ShowNotificationCenter();
    }

    private void BuildCalendar()
    {
        var culture = CultureInfo.CurrentCulture;
        var now = DateTime.Now;
        CalendarTime.Text = now.ToString("t", culture);
        CalendarDate.Text = now.ToString("D", culture);
        MonthTitle.Text = _month.ToString("Y", culture);

        MonthGrid.Children.Clear();
        var firstDay = culture.DateTimeFormat.FirstDayOfWeek;
        for (var i = 0; i < 7; i++)
        {
            var day = (DayOfWeek)(((int)firstDay + i) % 7);
            MonthGrid.Children.Add(new TextBlock
            {
                Text = culture.DateTimeFormat.GetShortestDayName(day),
                FontSize = 11,
                Foreground = DimInk,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6),
            });
        }

        var first = new DateTime(_month.Year, _month.Month, 1);
        var start = first.AddDays(-(((int)first.DayOfWeek - (int)firstDay + 7) % 7));
        for (var i = 0; i < 42; i++)
        {
            var date = start.AddDays(i);
            var today = date == DateTime.Today;
            var cell = new Grid { Height = 36 };
            if (today)
                cell.Children.Add(new Ellipse { Width = 32, Height = 32, Fill = TileOn });
            cell.Children.Add(new TextBlock
            {
                Text = date.Day.ToString(culture),
                FontSize = 12,
                FontWeight = today ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = today ? InkOn : date.Month == _month.Month ? InkOff : DimInk,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
            MonthGrid.Children.Add(cell);
        }
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

internal sealed record TileView(QuickTile Tile, string Glyph, string Label, Brush Background, Brush Foreground, double Opacity)
{
    public Visibility Chevron => Tile is QuickTile.Wifi or QuickTile.Bluetooth && Opacity >= 1 ? Visibility.Visible : Visibility.Collapsed;
}
