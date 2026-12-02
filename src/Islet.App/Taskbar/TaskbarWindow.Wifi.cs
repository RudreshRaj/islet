using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Security.Credentials;

namespace Islet.App.Taskbar;

// The Wi-Fi tile's arrow opens a network list inside the flyout, like the Windows Quick Settings panel.
internal sealed partial class TaskbarWindow
{
    private WiFiAdapter? _wifi;

    private void OnTileDetails(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if ((sender as FrameworkElement)?.DataContext is not TileView tile)
            return;
        if (tile.Tile == Core.Controls.QuickTile.Bluetooth)
        {
            QuickFlyout.IsOpen = false;
            Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
            return;
        }
        QuickMain.Visibility = Visibility.Collapsed;
        WifiPanel.Visibility = Visibility.Visible;
        _ = LoadWifiAsync();
    }

    private void OnWifiBack(object sender, RoutedEventArgs e) => ShowQuickMain();

    private void ShowQuickMain()
    {
        WifiPanel.Visibility = Visibility.Collapsed;
        QuickMain.Visibility = Visibility.Visible;
    }

    private void OnWifiRefresh(object sender, RoutedEventArgs e) => _ = LoadWifiAsync();

    private void OnWifiSettings(object sender, RoutedEventArgs e)
    {
        QuickFlyout.IsOpen = false;
        Process.Start(new ProcessStartInfo("ms-settings:network-wifi") { UseShellExecute = true });
    }

    private void OnLocationSettings(object sender, RoutedEventArgs e)
    {
        QuickFlyout.IsOpen = false;
        Process.Start(new ProcessStartInfo("ms-settings:privacy-location") { UseShellExecute = true });
    }

    private void SetWifiStatus(string? text, bool offerLocation = false)
    {
        WifiStatus.Text = text ?? "";
        WifiStatus.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        LocationButton.Visibility = offerLocation ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task LoadWifiAsync()
    {
        // Keep showing the last list while rescanning; only an empty list gets the "looking" line.
        SetWifiStatus(WifiList.Items.Count == 0 ? Strings.Wifi_Looking : null);
        try
        {
            if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed)
            {
                SetWifiStatus(Strings.Wifi_AccessDenied);
                return;
            }
            _wifi ??= (await WiFiAdapter.FindAllAdaptersAsync()).FirstOrDefault();
            if (_wifi is null)
            {
                SetWifiStatus(Strings.Wifi_NoAdapter);
                return;
            }
            await _wifi.ScanAsync();
            var connected = (await _wifi.NetworkAdapter.GetConnectedProfileAsync())?.ProfileName;
            var networks = _wifi.NetworkReport.AvailableNetworks
                .Where(n => !string.IsNullOrEmpty(n.Ssid))
                .GroupBy(n => n.Ssid)
                .Select(g => g.OrderByDescending(n => n.SignalBars).First())
                .OrderByDescending(n => n.Ssid == connected)
                .ThenByDescending(n => n.SignalBars)
                .Select(n => new WifiNetworkView(n, n.Ssid == connected))
                .ToList();
            WifiList.ItemsSource = networks;
            WifiScroll.ScrollToTop();
            if (networks.Count == 0)
                SetWifiStatus(Strings.Wifi_NoNetworks, offerLocation: true);
            else
                SetWifiStatus(null);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            SetWifiStatus(Strings.Wifi_NeedsLocation, offerLocation: true);
        }
    }

    private async void OnWifiNetwork(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WifiNetworkView view || _wifi is null || view.PasswordVisible)
            return;
        if (view.Connected)
        {
            _wifi.Disconnect();
            await LoadWifiAsync();
            return;
        }
        SetWifiStatus(Loc.F(Strings.Wifi_Connecting, view.Name));
        var result = await _wifi.ConnectAsync(view.Network, WiFiReconnectionKind.Automatic);
        if (result.ConnectionStatus == WiFiConnectionStatus.Success)
        {
            await LoadWifiAsync();
            RefreshTiles();
            return;
        }
        if (view.Secured)
        {
            SetWifiStatus(null);
            view.PasswordVisible = true;
            FocusPasswordBox(sender as DependencyObject);
            return;
        }
        SetWifiStatus(Loc.F(Strings.Wifi_CouldNotConnect, view.Name));
    }

    // The bar never takes focus; the password box needs the keyboard, so the flyout takes it just for this.
    private void FocusPasswordBox(DependencyObject? row)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (PresentationSource.FromVisual(WifiPanel) is HwndSource source)
                global::Windows.Win32.PInvoke.SetForegroundWindow(new global::Windows.Win32.Foundation.HWND(source.Handle));
            if (row is not null && FindChild<PasswordBox>(row) is { } box)
                box.Focus();
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private async void OnWifiConnectWithPassword(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WifiNetworkView view || _wifi is null)
            return;
        var row = (sender as FrameworkElement)?.Parent as DependencyObject;
        var password = row is null ? null : FindChild<PasswordBox>(row)?.Password;
        if (string.IsNullOrEmpty(password))
            return;
        SetWifiStatus(Loc.F(Strings.Wifi_Connecting, view.Name));
        var result = await _wifi.ConnectAsync(view.Network, WiFiReconnectionKind.Automatic, new PasswordCredential { Password = password });
        if (result.ConnectionStatus == WiFiConnectionStatus.Success)
        {
            await LoadWifiAsync();
            RefreshTiles();
        }
        else
            SetWifiStatus(result.ConnectionStatus == WiFiConnectionStatus.InvalidCredential ? Strings.Wifi_WrongPassword : Loc.F(Strings.Wifi_CouldNotConnect, view.Name));
    }

    private void OnPasswordKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is FrameworkElement { Parent: Panel row } && row.Children.OfType<Button>().FirstOrDefault() is { } connect)
            OnWifiConnectWithPassword(connect, new RoutedEventArgs());
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                return match;
            if (FindChild<T>(child) is { } nested)
                return nested;
        }
        return null;
    }
}

internal sealed class WifiNetworkView(WiFiAvailableNetwork network, bool connected) : INotifyPropertyChanged
{
    private bool _passwordVisible;

    public WiFiAvailableNetwork Network => network;
    public string Name => network.Ssid;
    public bool Connected { get; } = connected;
    public bool Secured => network.SecuritySettings.NetworkAuthenticationType is not (NetworkAuthenticationType.Open80211 or NetworkAuthenticationType.None);
    public string Status => Connected ? Strings.Wifi_Connected : Secured ? Strings.Wifi_Secured : Strings.Wifi_Open;
    public System.Windows.Media.Brush StatusBrush => Connected ? Accent : Dim;

    private static readonly System.Windows.Media.Brush Accent = Frozen(0xFF, 0x5C, 0xC8, 0xFF);
    private static readonly System.Windows.Media.Brush Dim = Frozen(0xB3, 0xFF, 0xFF, 0xFF);

    private static System.Windows.Media.Brush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
    public string Glyph => network.SignalBars switch { <= 1 => "", 2 => "", 3 => "", _ => "" };

    public bool PasswordVisible
    {
        get => _passwordVisible;
        set
        {
            _passwordVisible = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PasswordVisibility)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PasswordVisible)));
        }
    }

    public Visibility PasswordVisibility => _passwordVisible ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;
}
